# Phase 6: Push notifications (Firebase Cloud Messaging)

Status: ✅ Delivered, awaiting review. **Real delivery needs your Firebase project** (§2); until then the app shows "Push notifications aren't set up on the server yet".

Reminders now also arrive as **push notifications** on computers and phones, through **Firebase Cloud Messaging (FCM)**, using the official SDKs on both sides. The app is also an **installable PWA**, which iPhones need for web push.

---

## 1. How it works

```
Settings → "Turn on for this device"
  → browser asks for permission
  → push service worker registered (/firebase-messaging-sw.js, own scope)
  → Firebase JS SDK register()  → onRegistered(FID)
  → POST /api/devices/register { token: FID, platform, deviceName }

Daily reminder pass (Phase 5 engine) → Push channel
  → FirebaseAdmin SendEachForMulticastAsync(Fids = every active device)
  → FCM → Web Push → service worker
       app closed / in background → system notification (click opens the client)
       app open and focused       → toast inside the app
```

| Topic | Behaviour |
|---|---|
| Device address | The device's **Firebase Installation ID (FID)**. The current Firebase SDKs (JS 13.5, Admin .NET 3.7) deprecate registration tokens (`getToken`, `Tokens`), so the FID API is used instead. |
| Who receives | Every **active** device. Until sign-in (Phase 8) devices have **no owner** (`DeviceTokens.UserId` is NULL); Phase 8 attaches each device to the user who signs in on it. |
| One reminder = one notification | Title "Expiry reminder", text like `ABC Industries – CTE service expires in 7 days (18-12-2026).` Clicking opens that client. A newer reminder for the same client service **replaces** the older one on the device (tag `reminder-{client}-{service}`). |
| Delivery result | Sent if **at least one** device accepted it. Per-device errors are kept in the log. Devices FCM reports as gone (`Unregistered`, wrong sender, invalid ID) are **turned off automatically**. A server problem (bad key, network) never removes devices; the reminder is retried like an email (every 30 minutes). |
| Kept current | The app re-registers on every start (cheap: Firebase only contacts FCM on first registration, when the FID changes, or weekly). If Firebase rotates the FID, the new one is sent to the API. |
| Removed elsewhere | If a device is removed from the list on another computer, it notices on its next start and stops. |
| Offline / TTL | FCM keeps a message for up to 24 hours if the device is offline. |
| iPhone / iPad | Web push works only in the app **added to the Home Screen** (iOS 16.4+). Settings explains this on iOS Safari. |
| HTTPS | Browsers allow push only on HTTPS (or `localhost`). Production needs a certificate (Phase 10). |

---

## 2. Firebase setup (once, about 10 minutes)

You need a Google account. Everything below is in the **Firebase console**, https://console.firebase.google.com.

1. **Create a project** (or open an existing one). Google Analytics is not needed.
2. **Add a web app**: Project settings (gear icon) → General → *Your apps* → **Web** (`</>`). Any nickname; no Firebase Hosting. Copy these values from the `firebaseConfig` shown: `apiKey`, `authDomain`, `projectId`, `messagingSenderId`, `appId`.
3. **Web Push key (VAPID)**: Project settings → **Cloud Messaging** → *Web configuration* → *Web Push certificates* → **Generate key pair**. Copy the key (starts with `B…`).
4. **Server key**: Project settings → **Service accounts** → **Generate new private key**. A JSON file downloads. **It is a secret**: never commit or email it. In development it lives in the repository's **`secrets\`** folder (`secrets\firebase-service-account.json`): that folder is outside the API project, so it is never published with the website, and `.gitignore` excludes it.
5. Check *Cloud Messaging → Firebase Cloud Messaging API (V1)* shows **Enabled** (default for new projects).

### Give the values to the API

The service-account key is secret: it goes in **User Secrets** (development) or an **environment variable** (server). The web values are public identifiers, not secrets; they're sent to every browser. Development, from the repository folder:

```powershell
cd ClientExpiryReminder.API
dotnet user-secrets set "Firebase:CredentialsPath" "D:\Projects\Client Service Expiry Reminder System\secrets\firebase-service-account.json"
dotnet user-secrets set "Firebase:Web:ApiKey" "<apiKey>"
dotnet user-secrets set "Firebase:Web:AuthDomain" "<authDomain>"
dotnet user-secrets set "Firebase:Web:ProjectId" "<projectId>"
dotnet user-secrets set "Firebase:Web:MessagingSenderId" "<messagingSenderId>"
dotnet user-secrets set "Firebase:Web:AppId" "<appId>"
dotnet user-secrets set "Firebase:Web:VapidKey" "<Web Push public key>"
```

On the server (Phase 10): environment variables `Firebase__CredentialsPath`, `Firebase__Web__ApiKey`, `Firebase__Web__ProjectId`, and so on. Instead of a file path you can give the JSON itself in `Firebase:CredentialsJson` (User Secrets / `Firebase__CredentialsJson`).

Restart the API, open **Settings**, click **Turn on for this device**, allow notifications, then **Send test notification**. If something is missing, Settings says exactly which setting.

---

## 3. Screens

**Settings → Push notifications on your devices** (new panel):

| State | Shown |
|---|---|
| Off | **Turn on for this device** (asks for permission) |
| On | "This device receives reminders." · **Turn off** |
| Server not configured | Which Firebase setting is missing · **Check again** |
| Blocked | How to allow notifications in the browser's site settings |
| iPhone/iPad in Safari | How to add the app to the Home Screen |
| Old browser | Use a current Chrome, Edge, Firefox or Safari |

Below it: **Devices turned on (n)**, listing each device's name ("Chrome on Windows"), platform icon, last active and added time, and a "This device" mark. Each device has a **send test** button and a **remove** button (with confirmation). **Send test notification** sends to all devices.

The **Status** panel's Push line now shows *Ready · n devices*, *No devices turned on*, or *Not configured on the server*. The *Push notifications to admin devices* switch (Phase 5) still turns the channel on and off for reminders; the test button works either way.

**Installable app (PWA)**: browsers offer **Install** (Chrome/Edge address bar; Android "Add to Home screen"; iPhone Share → Add to Home Screen). It opens in its own window with the bell icon. When a new version is deployed, the installed app shows "A new version of the app is available · Reload".

---

## 4. API

| Method | Route | Purpose |
|---|---|---|
| GET | `/api/devices/push-config` ➕ | Public Firebase web values, and `enabled` / `reason` (what's missing on the server) |
| GET | `/api/devices` | Active devices, most recently used first |
| POST | `/api/devices/register` | `{ token: FID, platform: Android\|iOS\|Desktop\|Unknown, deviceName }`. Adds the device, or refreshes and re-activates it if the FID is known |
| DELETE | `/api/devices/{id}` | Stop push to a device. 404 if unknown or already off |
| POST | `/api/notifications/test` | `{ deviceId? }`. Test notification to every active device (or one); logged as type *Test*, channel *Push*. 400 if Firebase isn't configured or no device is on |

---

## 5. Code added

```
ClientExpiryReminder.API/
  Services/Notifications/FcmPushSender.cs   FirebaseAdmin: multicast to FIDs (500 per request), Web Push
                                            options (title, body, icon, badge, tag, 24 h TTL, high urgency),
                                            invalid-device detection, grouped errors
  Services/DeviceService.cs                 register / list / turn off devices, push-config, test push
  Controllers/DevicesController.cs          /api/devices
  Helpers/FirebaseOptions.cs                "Firebase" configuration section
  DTOs/DeviceDtos.cs
  Data/Migrations/…_MakeDeviceOwnerOptional DeviceTokens.UserId → NULL allowed
  (ReminderService: push carries the client link and a replace-tag; devices of a disabled user are skipped)
ClientExpiryReminder.UI/
  public/firebase-messaging-sw.js           push service worker (plain JS, no CDN): shows the notification,
                                            or hands it to the open app; click opens the client
  public/manifest.webmanifest, public/icons PWA manifest and icons (incl. maskable, Apple touch, badge)
  ngsw-config.json                          Angular service worker: app shell cached; /api never cached
  src/app/core/services/push.service.ts     permission → service worker → Firebase register() → FID → API;
                                            Firebase SDK loaded only when push is used
  src/app/pages/settings/devices-panel.*    the Settings panel
  src/app/services/device-api.service.ts, models/device.models.ts
```

New packages: **FirebaseAdmin 3.7.1** (API), **firebase 13.5** and **@angular/service-worker** (UI). The Firebase SDK is loaded on demand, so the app's start-up size grew by only 16 kB (service-worker support).

**Database change:** migration `MakeDeviceOwnerOptional` (one `ALTER COLUMN`). Development applies it on start (`MigrateOnStartup`). For the server, `Database\Migrations\ClientExpiryReminder_Idempotent.sql` has been regenerated and is safe to run again.

`.claude/launch.json` gained a **ui-prod** entry (`ng serve --configuration production --port 4300`) for trying the installable app and its service worker locally; the normal dev server (4200) has no Angular service worker.

---

## 6. Verification

| Check | Result |
|---|---|
| API unit tests | **147 passed** (130 earlier + 17 new): message built for FIDs with link/tag/TTL; grouped errors; missing key → clear error; register adds without owner; same FID updates and re-activates; empty ID rejected; list = active only, newest first; turn off + 404; push-config names missing settings; test push needs Firebase and a device; logs Sent / Failed; gone devices turned off; server failure keeps devices. Engine: owner-less devices included, disabled users' devices skipped, push links to the client and replaces per service |
| UI unit tests | **55 passed** (42 + 13): device names for Windows/Android/iPhone/iPad/macOS/Linux browsers; push states unsupported / not configured / off / blocked; a device removed elsewhere is forgotten |
| Push service worker (Node harness with FCM-shaped payloads) | App closed → system notification with icon, tag, link; app focused → in-app toast; app in background tab → system notification; data-only message; empty push ignored; links to other sites replaced; click focuses the open app or opens a new window |
| Builds | API 0 warnings (no deprecated FCM APIs used). UI production build OK, initial 864 kB / 182 kB compressed |
| API on LocalDB, no Firebase key | push-config explains the missing key; register ×2, blank FID and unknown platform rejected with field errors; list; test push → 400 "not configured"; unknown device → 404; status shows 2 devices |
| Browser, Settings | "Not set up on the server" with the reason; device list; test button → clear error toast; remove with confirmation → list and status updated; simulated push while open → toast; simulated click → opened `/clients/1` |
| Production build (port 4300) | Manifest valid, 3 icons load; Angular worker active at `/` and controls the page; push worker active in its own scope alongside it and not cached by the Angular worker; `/api` passes through |
| Migration | Applied to LocalDB: `DeviceTokens.UserId` nullable, index kept |
| Not verified here | **Real delivery through FCM**: needs your Firebase project (§2). Then: Settings → Turn on → Send test notification, and *Send due reminders now* with the Push switch on |

---

## 7. Known points

- Until Phase 8, anyone who can open the app can turn devices on or off; every device gets every reminder.
- npm shows "allow-scripts" warnings for two Firebase packages' install scripts. They're not needed (the builds and tests pass without them).
- Safari on macOS and iOS also uses FCM Web Push; iOS needs the Home Screen app.
- One notification per reminder; a daily summary notification can be added if preferred.

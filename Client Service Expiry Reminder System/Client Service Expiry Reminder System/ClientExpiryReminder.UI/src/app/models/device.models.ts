import { ServiceStatus, ServiceType } from './client.models';

/** Matches the API's DevicePlatform enum. */
export type DevicePlatform = 'Android' | 'iOS' | 'Desktop' | 'Unknown';

/** A browser or phone that receives push notifications (GET /api/devices). */
export interface Device {
  id: number;
  platform: DevicePlatform;
  /** e.g. "Chrome on Windows". */
  deviceName: string | null;
  createdAt: string;
  lastSeenAt: string | null;
}

/** POST /api/devices/register. */
export interface RegisterDeviceRequest {
  /** The device's Firebase Installation ID (FID) from onRegistered(). */
  token: string;
  platform: DevicePlatform;
  deviceName: string | null;
}

/** GET /api/devices/push-config: public Firebase web values, and whether push works on the server. */
export interface PushConfig {
  enabled: boolean;
  reason: string | null;
  apiKey: string | null;
  authDomain: string | null;
  projectId: string | null;
  messagingSenderId: string | null;
  appId: string | null;
  vapidKey: string | null;
}

/** GET /api/clients/{id}/push: the client's personal sign-up link and their devices. */
export interface ClientPush {
  signUpLink: string;
  devices: Device[];
}

/** GET /api/subscribe/{link}: the client's personal page. */
export interface SubscribePage {
  clientName: string;
  services: SubscribeService[];
  pushConfig: PushConfig;
}

export interface SubscribeService {
  serviceType: ServiceType;
  serviceName: string;
  expiryDate: string;
  daysRemaining: number;
  status: ServiceStatus;
}

export const PLATFORM_ICONS: Record<DevicePlatform, string> = {
  Android: 'phone_android',
  iOS: 'phone_iphone',
  Desktop: 'computer',
  Unknown: 'devices',
};

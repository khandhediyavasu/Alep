# Automatic deployment (GitHub Actions)

Every push to `main`:

1. **CI** (`.github/workflows/ci.yml`): API build and tests, UI unit tests and production build, and a check that both Docker images build.
2. **Deploy** (`.github/workflows/deploy.yml`), only if CI passed:
   - copies the code to the server over SSH. The server's `.env` and `secrets/` are never sent or changed.
   - runs `deploy/deploy.sh` on the server, which:
     1. backs up the database to a `.bak` file inside the SQL Server volume (the newest 10 are kept)
     2. builds the new images and restarts the stack. The API applies database migrations as it starts.
     3. waits for `api` and `web` to report healthy. If they don't, it **rolls back to the previous images** and the run turns red.
   - calls `https://<your site>/health` as a final check.

Pull requests and other branches run CI only. Deploy can also be started by hand: **Actions → Deploy → Run workflow**.

---

## One-time setup

### 1. On the server

You need Docker with the compose plugin (`docker compose version`), rsync (`sudo apt install rsync`), and a user that can run docker without sudo.

```bash
# A deploy user (or use an existing one) that may run docker
sudo adduser --disabled-password --gecos "" deploy
sudo usermod -aG docker deploy

# The folder the stack runs from (if the stack already runs on this server, use that folder instead)
sudo mkdir -p /opt/alep-reminder && sudo chown deploy:deploy /opt/alep-reminder
```

That folder must already contain **`docker-compose.yml`** and a filled-in **`.env`** (copy `.env.example`), plus `secrets/` if you use Firebase. Otherwise the workflow stops before changing anything. If the stack is already running there, nothing else is needed.

> Always run the stack from that one folder: the compose project name `alep-reminder` keeps the database volume, so moving folders does not lose data.

### 2. An SSH key just for deployments

On your own computer (not the server):

```bash
ssh-keygen -t ed25519 -C "github-deploy-alep" -f alep_deploy_key -N ""
```

- Put the **public** key `alep_deploy_key.pub` on the server, in `/home/deploy/.ssh/authorized_keys`.
- Get the server's host key (it stops GitHub from connecting to an impostor):
  ```bash
  ssh-keyscan -p 22 your-server-address
  ```

### 3. GitHub secrets

In the repository, open **Settings → Secrets and variables → Actions**.

**Secrets:**

| Name | Value |
|---|---|
| `DEPLOY_HOST` | Server address, e.g. `203.0.113.10` or `server.example.com` |
| `DEPLOY_USER` | `deploy` |
| `DEPLOY_PATH` | `/opt/alep-reminder` (the folder from step 1) |
| `DEPLOY_SSH_KEY` | The whole **private** key file `alep_deploy_key`, including the BEGIN/END lines |
| `DEPLOY_KNOWN_HOSTS` | The output of `ssh-keyscan` above |
| `DEPLOY_PORT` | Optional: only if SSH is not on port 22 |

**Variables tab:**

| Name | Value |
|---|---|
| `PUBLIC_URL` | `https://alep.inovaraa.com`, used for the final health check and shown on each deployment |

Then delete the private key file from your computer.

### 4. Optional: approve each deployment

Under **Settings → Environments → production → Required reviewers**, add yourself. Each deployment then waits for your click after CI passes.

---

## If the server is not reachable from the internet

GitHub's runners connect from the internet. If SSH on the server only works inside the office network, install a [self-hosted runner](https://docs.github.com/actions/hosting-your-own-runners) on the server (or on a machine in that network). Then change `runs-on: ubuntu-latest` to `runs-on: self-hosted` in the `deploy` job.

## Restoring a backup

Backups are in the SQL Server volume, at `/var/opt/mssql/backup/`. To restore one, stop the API first:

```bash
cd /opt/alep-reminder
docker compose exec db ls -lt /var/opt/mssql/backup/      # pick a file
docker compose stop api
docker compose exec db bash -c 'SQLCMDPASSWORD="$MSSQL_SA_PASSWORD" /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -Q "RESTORE DATABASE [ClientExpiryReminder] FROM DISK = N'\''/var/opt/mssql/backup/FILE.bak'\'' WITH REPLACE"'
docker compose start api
```

These backups protect against a bad deployment, not against losing the server's disk. Copy them off the server regularly too.

## Deploying by hand

```bash
cd /opt/alep-reminder && bash deploy/deploy.sh
```

# Hosting AFISOL HiveP Prototype on `192.168.0.40`

The prototype is configured to listen on `0.0.0.0:3456` with **zero npm dependencies** (uses built-in Node.js `node:sqlite`, so it does not require MS SQL Server to run).

## Step 1: Copy Prototype to the Shared Folder (`192.168.0.40`)
From your local PowerShell (map the share when prompted for `serverdev` credentials):

```powershell
net use Z: \\192.168.0.40\DEVELOPER /user:serverdev
New-Item -ItemType Directory -Force -Path Z:\AFISOL_HIVEP_PROTOTYPE
Copy-Item -Recurse -Force d:\AFISOL_HIVEP\prototype\* Z:\AFISOL_HIVEP_PROTOTYPE\
```

## Step 2: Start the Server on `192.168.0.40` (via AnyDesk / RDP)
1. Ensure **Node.js v22.5+ (recommended v26)** is installed on `192.168.0.40`.
2. Open PowerShell on `192.168.0.40`, navigate to the copied `AFISOL_HIVEP_PROTOTYPE` folder, and run:
   ```powershell
   node server.mjs
   ```
3. Allow TCP port `3456` in Windows Defender Firewall on `192.168.0.40` (one-time, as Administrator):
   ```powershell
   New-NetFirewallRule -DisplayName "AFISOL HiveP 3456" -Direction Inbound -LocalPort 3456 -Protocol TCP -Action Allow
   ```

## Step 3: Access from Any LAN Machine
Open **http://192.168.0.40:3456** in your browser.

> **Note on SQL Server:** The prototype uses `hivep.db` (SQLite) for zero-config hosting. If you want to migrate the prototype backend to MS SQL Server on `192.168.0.40`, install the `mssql` package (`npm install mssql`) and port `db.mjs` queries to T-SQL.

# SeisTimer

Seismic operation timer: SOL planning, MMO/PAM pre-watch interlock, Soft Start and role views (Main, ECR, Gunners), with live updates to every connected browser.

Runs as an ASP.NET Core (.NET 10) web app on Linux behind a reverse proxy, with user accounts and an activity log in SQLite.

## Run

```bash
dotnet publish SeisTimer/SeisTimer.csproj -c Release -o app
SEISTIMER_DATA=./data SEISTIMER_URL=http://127.0.0.1:3002 dotnet app/SeisTimer.dll
```

- `SEISTIMER_DATA`: folder for the database, profiles and operation state (never commit it).
- `SEISTIMER_URL`: listen address; put it behind HTTPS (e.g. Nginx).

## Accounts

Create the first admin on the server, then manage other users in the app (⚙ → Users & activity log):

```bash
SEISTIMER_DATA=./data dotnet app/SeisTimer.dll user add <username> admin
```

Roles: `admin` (operator + users), `main` (operator), `ecr` and `gunners` (read-only views).

Prototype: not a sole safety-critical timing system.

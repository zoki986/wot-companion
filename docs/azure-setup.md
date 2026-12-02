# Hosting on Azure App Service (Free F1)

About 20 minutes, once. Afterwards every push to `main` deploys automatically.
Cost: **€0** as long as the plan stays **F1** and Application Insights stays off.

## 1. Create the web app

Azure portal → **Create a resource** → **Web App**.

| Field | Value |
|---|---|
| Resource group | Create new: `wot-companion` |
| Name | Something unique, e.g. `wotc-yourname` |
| Publish | Code |
| Runtime stack | **.NET 10 (LTS)** |
| Operating system | **Windows** |
| Region | Any EU region with Free quota (Italy North worked; see the note below) |
| Pricing plan | Create new → **Explore pricing plans** → **Free F1** |

- **Monitoring** tab: Application Insights → **No** (it bills by data volume).
- **Deployment** tab: **Continuous deployment: Disable**, **Basic authentication: Enable** (the publish profile in step 4 needs it).
- **Review + create** → **Create**.

> **"Operation cannot be completed without additional quota … F1 App Service instances: 0"**
> means this subscription has no Free quota in that region. Nothing was created; repeat the wizard with
> another region (Italy North, West Europe, North Europe, Sweden Central). Or request quota at
> https://aka.ms/azure-quota → App Service → *F1 App Service instances* → new limit 1 (free).

On the app's **Overview**, note the **Default domain** (e.g. `wotc-yourname-abc123.westeurope-01.azurewebsites.net`).
New apps can get a random suffix, so always copy it from there.

## 2. App settings

Web app → **Settings → Environment variables** → **App settings** → add:

| Name | Value |
|---|---|
| `WG_APP_ID` | Your Wargaming application ID |
| `Access__AllowedUsers__0` | Your GitHub username |
| `WG_ACCOUNT` | Your WoT EU nickname (optional: shows the tanks you've played) |

Use a Wargaming application of type **Mobile/Standalone**. App Service sends requests from several
outbound IPs, and a *Server* application accepts at most 5 whitelisted IPs.

Your lists, the downloaded data and the API cache are written to `%HOME%\data\wot-companion`,
which survives restarts and redeploys.

## 3. Sign-in with GitHub

1. GitHub → **Settings → Developer settings → OAuth Apps → New OAuth App**
   - Homepage URL: `https://<default domain>`
   - Authorization callback URL: `https://<default domain>/.auth/login/github/callback`
   - **Register** → copy the **Client ID** → **Generate a new client secret** → copy it.
2. Azure: web app → **Settings → Authentication → Add identity provider** → **GitHub**
   - Paste the client ID and secret.
   - **Restrict access**: Require authentication.
   - **Unauthenticated requests**: HTTP 302 Found redirect.
   - **Add**.

Any GitHub account can complete the sign-in, but the app itself lets in only the names in
`Access__AllowedUsers__*`. If App Service sign-in is ever switched off, the app refuses everyone
rather than trusting an unverified identity header.

## 4. Deploy from GitHub

1. If you didn't enable Basic authentication in the wizard: web app → **Settings → Configuration → General settings** → **SCM Basic Auth Publishing Credentials: On** → Save.
2. **Overview → Download publish profile**.
3. GitHub repo → **Settings → Secrets and variables → Actions**:
   - **Secrets** → New: `AZURE_WEBAPP_PUBLISH_PROFILE` = the whole content of the downloaded file.
   - **Variables** → New: `AZURE_WEBAPP_NAME` = the web app's name (e.g. `wotc-yourname`).
4. **Actions → Deploy to Azure → Run workflow** (or push to `main`).

## 5. First run

Open `https://<default domain>`, sign in with GitHub, press **Update data** in the header.
The first update takes 5–8 minutes; keep the page open (it shows progress).

## Limits of the free tier

- 60 CPU minutes per day, shared by all Free apps in the same region of your subscription.
  A data update spends most of its time waiting on the API; page views use almost nothing.
- No "Always On": after some idle time the first request takes a few seconds.
- No SLA; fine for a personal tool.

## Optional: a cost alarm

**Cost Management → Budgets → Add**: €1 per month, email alert at 100%.
Budgets are free and tell you if anything ever starts costing money.

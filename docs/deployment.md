# Deployment till Azure

Två separata GitHub Actions publicerar från `master`:

| Ändring | Workflow | Azure-app |
| --- | --- | --- |
| `backend/**` | `deploy-api.yml` | ASP.NET Core API |
| `app/**`, `public/**`, npm-filer eller Next.js-konfiguration | `deploy-web.yml` | Next.js |
| Båda delarna | Båda workflows | Båda apparna |

Ändringar i respektive workflow publicerar den delen igen. Setup-scriptet är
gemensamt och triggar båda. Dokumentationsändringar publicerar inte.
**Run workflow** fungerar också, men välj `master`; andra grenar publicerar inte.

Bygge och kontroller körs på GitHubs runners. Azure får färdiga ZIP-paket,
så App Service behöver inte bygga källkoden eller installera npm-paket.
Next.js-paketet innehåller standalone-servern, dess beroenden, statiska filer
och `public/media`. Det är inte en statisk export.

## 1. Förbered verktyg och åtkomst

Installera [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli)
och [GitHub CLI](https://cli.github.com/). Node.js 24 och projektets npm-beroenden
behövs också.

```bash
az login
gh auth login
npm ci
az account list --output table
```

Du behöver repository-adminåtkomst på GitHub och Azure-behörighet att skapa
resurser och managed identities samt tilldela roller, exempelvis Contributor
plus Role Based Access Control Administrator på resource group/subscription.

Kontrollera att `.env.local` har alla sju fungerande
`NEXT_PUBLIC_FIREBASE_*`-värden från Firebase-webbappen. Scriptet läser dessa;
lokala API- och webb-URL:er ersätts med de faktiska Azure-adresserna.
Firebase-servicekontots JSON-fil ska ligga **utanför repot**.

## 2. Kör setup en gång

Från repository-roten, ersätt exemplen med dina värden:

```bash
export AZURE_SUBSCRIPTION_ID="din-subscription-id"
export AZURE_WEB_APP_NAME="ditt-unika-quzzler-web"
export AZURE_API_APP_NAME="ditt-unika-quzzler-api"
export AZURE_REUSE_PLAN=no
export AZURE_RESOURCE_GROUP="quzzler-free"
export AZURE_PLAN_NAME="quzzler-free-plan"
export AZURE_SKU=F1
export FIREBASE_CREDENTIALS_FILE="/absolut/sökväg/till/firebase-servicekonto.json"
export CONFIRM_AZURE_COSTS=yes

bash scripts/setup-azure.sh
```

Standard är en separat Linux **Free F1-plan** i `swedencentral` för webbappen
och API:t. F1-planens compute är gratis; Firebase och andra tjänster har egna
kvoter och eventuell prissättning. Kostnadsbekräftelsen krävs fortfarande.
Ingen automatisk uppgradering till en betald plan görs om F1 inte finns tillgänglig.
Valfria inställningar: `AZURE_RESOURCE_GROUP` (standard `quzzler-prod`),
`AZURE_LOCATION`, `AZURE_PLAN_NAME`, `AZURE_SKU` och `AZURE_IDENTITY_NAME`.
`AZURE_SKU=B1` kan användas för en egen betald plan med Always On.
`GH_REPO` har standardvärdet `Alex-Abrahamsson/quzzler`.

### F1: vila och kvoter

Always On och plattformens automatiska hälsopollning används inte på F1.
API:ts `/health` finns kvar och Actions anropar det efter publicering.
Det läggs inte in något keep-alive-jobb.

API:t kan gå i vila utan inkommande anrop. Ett nytt anrop startar det igen,
med möjlig kallstartsfördröjning. Städjobbet gör en körning direkt vid startup
och fortsätter sedan med sitt vanliga intervall; det arbetar inte under vila.
Rumsdata ligger kvar i Firebase, inte enbart i API-processens minne.

F1 har CPU-, minnes-, trafik- och lagringskvoter. **CPU-kvot är inte viloläge:**
om CPU- eller trafikkvoten tar slut kan Azure svara HTTP 403 tills kvoten
återställs. Ett nytt anrop väcker då inte appen. Se
[Azure App Service-kvoter](https://learn.microsoft.com/azure/app-service/web-sites-monitor).
F1 är därför för test, utan garanti för en oavbruten spelkväll.

### Återanvänd endast en plan som är avsedd för Quzzler

**Använd inte kundapparnas B1-plan.** Välj en egen Quzzler-plan. Lista dina planer:

```bash
az appservice plan list \
  --query "[].{Name:name,ResourceGroup:resourceGroup,Location:location,Linux:reserved,SKU:sku.name,Workers:sku.capacity}" \
  --output table
```

Lägg till dessa inställningar till de obligatoriska värdena ovan, **innan**
du kör setup:

```bash
export AZURE_REUSE_PLAN=yes
export AZURE_PLAN_NAME="namnet-på-din-befintliga-plan"
export AZURE_RESOURCE_GROUP="planens-resource-group"
export AZURE_SKU=F1

bash scripts/setup-azure.sh
```

Med `AZURE_REUSE_PLAN=yes` skapas ingen ny plan eller resource group.
Om namn eller resource group är fel avbryts scriptet i stället för att skapa
en annan plan. Planens region används automatiskt; SKU och worker-antal
ändras inte. Planen måste vara **Linux F1**, eller Basic/högre med **en worker**.
För en egen betald plan anger du exempelvis `AZURE_SKU=B1`.
Med `AZURE_SKU=F1` avbryts scriptet om den valda planen är betald.
Scriptet avbryter för en Windows-plan eller flera betalda workers utan att ändra dem.
De två apparna delar CPU och minne med eventuella befintliga appar på planen.
Om ett valt appnamn redan tillhör en annan plan avbryts setup innan appar ändras.

Scriptet:

- Skapar eller konfigurerar två appar med Node.js 24 respektive .NET 10.
- Aktiverar HTTPS. Always On och plattformens hälsokontroll aktiveras endast
  på Basic eller högre; på F1 är Always On avstängt.
- Lägger Firebase-adminnyckeln i API:ts App Settings utan att skriva den i
  terminalen eller lägga den i GitHub. Tillfälliga filer har privata rättigheter
  och tas bort vid avslut.
- Sätter API:ts `AllowedOrigins__0` till webbappens faktiska HTTPS-adress.
- Skapar en user-assigned managed identity med GitHub-federering för
  **enbart `refs/heads/master`** och rollen **Website Contributor** på de två apparna.
- Sätter GitHub Actions secrets och variables automatiskt.

Scriptet kan köras igen med samma namn. Befintliga appinställningar som det
hanterar uppdateras, inklusive Firebase-nyckeln. Det tar inte bort resurser.
En befintlig plans SKU och skalning ändras inte. `AZURE_SKU` används bara när
en ny plan skapas. Azure-rolltilldelningar kan ta några minuter att slå igenom.

Kör **bara en API-instans**: rummens ändringar låses i den processen.
Aktivera inte autoskalning eller fler workers innan distribuerad låsning är byggd.

## 3. Push och följ deployment

Checka in workflows, scriptet och de tillhörande konfigurationsändringarna.
När de finns på `master` och du pushar körs respektive workflow.

```bash
git push origin master
gh run list --branch master --limit 5
```

Första gången kan du starta båda manuellt från GitHub Actions eller med:

```bash
gh workflow run deploy-api.yml --ref master
gh workflow run deploy-web.yml --ref master
```

Deploy-jobben får kortlivade Azure-token via **OIDC**. Inget publish profile
eller permanent Azure-lösenord behövs. Byggjobben har inte OIDC-behörighet.
Deployments till samma app körs i följd; API och frontend är oberoende.

## Inställningar som setup-scriptet skapar

GitHub secrets: `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID`.
Dessa är identitets-ID:n, inte Firebase-adminnyckeln.

GitHub variables:

- `AZURE_RESOURCE_GROUP`, `AZURE_WEB_APP_NAME`, `AZURE_API_APP_NAME`
- `AZURE_WEB_URL`, `AZURE_API_URL`
- `NEXT_PUBLIC_API_BASE_URL`, `NEXT_PUBLIC_SITE_URL`
- Alla sju `NEXT_PUBLIC_FIREBASE_*` från `.env.local`

`NEXT_PUBLIC_*` är avsiktligt synligt i webbläsaren. Firebase-webbappens API-key
är inte servicekontots privata nyckel. Skydda databaserna med Firebase-regler;
lägg aldrig adminnyckeln i frontendinställningar.

API App Settings inkluderar `Firebase__ProjectId`, `Firebase__DatabaseUrl`,
`Firebase__CredentialsJson`, `AllowedOrigins__0`, `ASPNETCORE_ENVIRONMENT=Production`
och `WEBSITE_RUN_FROM_PACKAGE=1`. `appsettings.Development.json` publiceras inte.
Frontend kör `node server.js`, med `HOSTNAME=0.0.0.0`, `NODE_ENV=production`
och Azure-plattformens `PORT`. Webbpaketet extraheras till skrivbar lagring så
Next.js kan skriva sin cache. Azure/Oryx-bygge är avstängt för båda apparna.

Actions bygger med `QUZZLER_STANDALONE=true`; lokala `npm run dev`,
`npm run build` och `npm start` behåller det vanliga Next.js-flödet.
Publika URL:er och Firebase-värden bakas in vid bygget: ändrar du dem i GitHub,
kör webb-workflow igen. Att bara ändra Azure App Settings räcker inte.
En egen domän kräver också uppdaterad `NEXT_PUBLIC_SITE_URL` och API-CORS.

## Vid fel

Saknade GitHub variables ger ett tydligt fel före webb-bygget. OIDC-fel:
kontrollera identitetens GitHub-subject, att körningen använder `master`,
och att Azure-rollen har hunnit slå igenom. Azure-runtimekontrollen i setup
avbryter om Node.js 24 eller .NET 10 inte listas. Azure CLI 2.90 returnerar
runtime-objekt med ett `config`-fält; scriptet läser detta från JSON och
stöder även äldre listor med runtime-strängar. Visa tillgängliga versioner med:

```bash
az webapp list-runtimes --os linux --output table
```

Planens Linux-flagga kan ligga under `properties.reserved` i nyare CLI-svar,
eller `reserved` i äldre svar. Scriptet stöder båda. Detsamma gäller apparnas
`serverFarmId` och `defaultHostName`. Saknade värden avbryter setup i stället
för att konfigurera fel plan eller tomma URL:er.
Identitets-ID:n stöds också både direkt och under `properties`. Federerade
credentials läses som en hel JSON-lista: en tom lista skapar `github-master`,
medan befintlig federering måste ha rätt repository, branch, issuer och audience.
GitHubs OIDC-subject innehåller nu immutabla ägar- och repository-ID:n:
`repo:OWNER@OWNER_ID/REPO@REPO_ID:ref:refs/heads/master`. Scriptet hämtar ID:n
från GitHub och migrerar sin gamla namnbaserade `github-master`-koppling
för samma repo och branch. Andra subjects eller fel issuer/audience skrivs inte över.
Vid `AADSTS700213` med detta ID-baserade subject, kör setup-scriptet igen
och använd sedan **Re-run failed jobs** i GitHub Actions. Detta är inte ett
fel som löses med interaktiv `az login` på GitHubs runner.

```bash
az webapp log tail --resource-group quzzler-prod --name ditt-unika-quzzler-api
az webapp log tail --resource-group quzzler-prod --name ditt-unika-quzzler-web
```

Actions kontrollerar API:ts `/health` och webbappens `/` efter publicering.
Det verifierar start och HTTP-svar, inte en hel spelomgång eller Firebase-regler.
Förvara gärna adminnyckeln som en Azure Key Vault-referens när driften är på plats.

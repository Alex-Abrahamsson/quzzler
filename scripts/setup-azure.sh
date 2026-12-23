#!/usr/bin/env bash
set -euo pipefail
umask 077

for tool in az gh node; do
  command -v "$tool" >/dev/null || { echo "Missing tool: $tool" >&2; exit 1; }
done

: "${AZURE_SUBSCRIPTION_ID:?Set AZURE_SUBSCRIPTION_ID}"
: "${AZURE_WEB_APP_NAME:?Set a globally unique AZURE_WEB_APP_NAME}"
: "${AZURE_API_APP_NAME:?Set a globally unique AZURE_API_APP_NAME}"
: "${FIREBASE_CREDENTIALS_FILE:?Set the path to your Firebase service-account JSON}"
if [[ "${CONFIRM_AZURE_COSTS:-}" != yes ]]; then
  echo "Review Azure costs, then set CONFIRM_AZURE_COSTS=yes. F1 compute is free; other services may incur charges." >&2
  exit 1
fi

RESOURCE_GROUP="${AZURE_RESOURCE_GROUP:-quzzler-prod}"
LOCATION="${AZURE_LOCATION:-swedencentral}"
PLAN="${AZURE_PLAN_NAME:-quzzler-plan}"
REUSE_PLAN="${AZURE_REUSE_PLAN:-no}"
case "$REUSE_PLAN" in
  yes)
    : "${AZURE_RESOURCE_GROUP:?Set AZURE_RESOURCE_GROUP to the existing resource group}"
    : "${AZURE_PLAN_NAME:?Set the existing AZURE_PLAN_NAME}"
    ;;
  no) ;;
  *) echo "AZURE_REUSE_PLAN must be yes or no." >&2; exit 1 ;;
esac
SKU="${AZURE_SKU:-F1}"
IDENTITY="${AZURE_IDENTITY_NAME:-quzzler-github}"
REPOSITORY="${GH_REPO:-Alex-Abrahamsson/quzzler}"
for name in "$AZURE_WEB_APP_NAME" "$AZURE_API_APP_NAME" "$RESOURCE_GROUP" "$PLAN" "$IDENTITY"; do
  [[ "$name" =~ ^[a-zA-Z0-9-]+$ ]] || { echo "Resource names must contain only letters, digits and hyphens." >&2; exit 1; }
done
[[ "$AZURE_WEB_APP_NAME" != "$AZURE_API_APP_NAME" ]] || { echo "The two apps need different names." >&2; exit 1; }
[[ "$REPOSITORY" =~ ^[a-zA-Z0-9_.-]+/[a-zA-Z0-9_.-]+$ ]] || { echo "Invalid GH_REPO." >&2; exit 1; }

ROOT="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
TEMP_DIR="$(mktemp -d)"
cleanup() {
  rm -f -- "$TEMP_DIR/api-settings.json" "$TEMP_DIR/public-config.tsv"
  rmdir -- "$TEMP_DIR"
}
trap cleanup EXIT
trap 'exit 129' HUP
trap 'exit 130' INT
trap 'exit 143' TERM

node - "$ROOT" "$FIREBASE_CREDENTIALS_FILE" "$TEMP_DIR" <<'JS'
const fs = require("node:fs");
const path = require("node:path");
const [root, credentialsPath, temporary] = process.argv.slice(2);
const { loadEnvConfig } = require(path.join(root, "node_modules/@next/env"));
loadEnvConfig(root, false, { info() {}, error() { throw new Error("Cannot load frontend environment files."); } });
const keys = [
  "NEXT_PUBLIC_FIREBASE_API_KEY", "NEXT_PUBLIC_FIREBASE_AUTH_DOMAIN",
  "NEXT_PUBLIC_FIREBASE_DATABASE_URL", "NEXT_PUBLIC_FIREBASE_PROJECT_ID",
  "NEXT_PUBLIC_FIREBASE_STORAGE_BUCKET", "NEXT_PUBLIC_FIREBASE_MESSAGING_SENDER_ID",
  "NEXT_PUBLIC_FIREBASE_APP_ID",
];
for (const key of keys) {
  if (!process.env[key] || /[\r\n\t]/.test(process.env[key])) throw new Error(`Missing or invalid ${key} in .env.local.`);
}
let credentials;
try {
  credentials = JSON.parse(fs.readFileSync(credentialsPath, "utf8"));
} catch (error) {
  if (error instanceof SyntaxError) throw new Error("The Firebase credentials file is not valid JSON.");
  throw error;
}
if (!credentials || credentials.type !== "service_account" || typeof credentials.private_key !== "string" ||
    !credentials.private_key || typeof credentials.client_email !== "string" || !credentials.client_email) {
  throw new Error("The credentials file must contain a Firebase service account.");
}
if (credentials.project_id !== process.env.NEXT_PUBLIC_FIREBASE_PROJECT_ID) {
  throw new Error("Frontend Firebase project and service account must match.");
}
const database = new URL(process.env.NEXT_PUBLIC_FIREBASE_DATABASE_URL);
if (database.protocol !== "https:" || database.username || database.password ||
    !/\.(firebasedatabase\.app|firebaseio\.com)$/.test(database.hostname)) {
  throw new Error("Use the HTTPS Firebase Realtime Database URL.");
}
fs.writeFileSync(path.join(temporary, "api-settings.json"), JSON.stringify({
  ASPNETCORE_ENVIRONMENT: "Production",
  SCM_DO_BUILD_DURING_DEPLOYMENT: "false",
  ENABLE_ORYX_BUILD: "false",
  WEBSITE_RUN_FROM_PACKAGE: "1",
  Firebase__ProjectId: credentials.project_id,
  Firebase__DatabaseUrl: database.href,
  Firebase__CredentialsJson: JSON.stringify(credentials),
}), { mode: 0o600 });
fs.writeFileSync(path.join(temporary, "public-config.tsv"),
  keys.map((key) => `${key}\t${process.env[key]}`).join("\n") + "\n", { mode: 0o600 });
JS

az account set --subscription "$AZURE_SUBSCRIPTION_ID"
gh auth status >/dev/null
REPOSITORY_JSON="$(gh api "repos/$REPOSITORY")"
SUBJECT="$(node - "$REPOSITORY_JSON" <<'JS'
const repository = JSON.parse(process.argv[2]);
if (repository.permissions?.admin !== true) {
  throw new Error("GitHub repository admin access is required to configure Actions secrets and variables.");
}
if (!Number.isSafeInteger(repository.owner?.id) || repository.owner.id <= 0 ||
    !Number.isSafeInteger(repository.id) || repository.id <= 0 ||
    typeof repository.owner?.login !== "string" || !repository.owner.login ||
    typeof repository.name !== "string" || !repository.name) {
  throw new Error("GitHub did not return the repository name and immutable owner/repository IDs.");
}
console.log(`repo:${repository.owner.login}@${repository.owner.id}/${repository.name}@${repository.id}:ref:refs/heads/master`);
JS
)"
TENANT_ID="$(az account show --query tenantId --output tsv)"
RUNTIMES_JSON="$(az webapp list-runtimes --os linux --output json)"
NODE_RUNTIME="$(node - "$RUNTIMES_JSON" <<'JS'
const runtimes = JSON.parse(process.argv[2]);
if (!Array.isArray(runtimes)) throw new Error("Azure returned an unexpected runtime list format.");
const configs = runtimes.map((runtime, index) => {
  const config = typeof runtime === "string" ? runtime : runtime?.config;
  if (typeof config !== "string") throw new Error(`Azure runtime entry ${index} has no config string.`);
  return config.trim().replace("|", ":");
});
const nodeRuntime = configs.find((config) => /^NODE:24(-lts)?$/i.test(config));
if (!nodeRuntime) {
  throw new Error("Azure does not list Node.js 24. Check: az webapp list-runtimes --os linux --output table");
}
if (!configs.some((config) => /^DOTNETCORE:10\.0$/i.test(config))) {
  throw new Error("Azure does not list .NET 10. Check: az webapp list-runtimes --os linux --output table");
}
console.log(nodeRuntime);
JS
)"

if [[ "$REUSE_PLAN" == no ]]; then
  if [[ "$(az group exists --name "$RESOURCE_GROUP" --output tsv)" == false ]]; then
    az group create --name "$RESOURCE_GROUP" --location "$LOCATION" --output none
  fi
  EXISTING_PLAN="$(az appservice plan list --resource-group "$RESOURCE_GROUP" \
    --query "[?name=='$PLAN'].name | [0]" --output tsv)"
  if [[ -z "$EXISTING_PLAN" ]]; then
    case "$SKU" in
      D1) echo "Shared D1 hosting is not supported; choose F1 or Basic and higher." >&2; exit 1 ;;
    esac
    WORKER_ARGS=()
    if [[ "$SKU" != F1 ]]; then
      WORKER_ARGS=(--number-of-workers 1)
    fi
    az appservice plan create --name "$PLAN" --resource-group "$RESOURCE_GROUP" \
      --location "$LOCATION" --is-linux --sku "$SKU" "${WORKER_ARGS[@]}" --output none
  fi
fi
PLAN_JSON="$(az appservice plan show --name "$PLAN" --resource-group "$RESOURCE_GROUP" --output json)"
PLAN_CONFIGURATION="$(node - "$PLAN_JSON" "$SKU" <<'JS'
const plan = JSON.parse(process.argv[2]);
const requestedSku = process.argv[3];
const reserved = plan.reserved ?? plan.properties?.reserved;
if (reserved !== true) throw new Error("The App Service plan must be Linux, not Windows.");
const isFree = plan.sku?.name === "F1" && plan.sku?.tier === "Free";
if (requestedSku === "F1" && !isFree) {
  throw new Error("F1 was requested but this plan is not Free. Choose a separate F1 plan; existing plans are not changed.");
}
if (!isFree && !/^(Basic|Standard|Premium(V\d+)?|Isolated(V\d+)?)$/.test(plan.sku?.tier)) {
  throw new Error("The App Service plan must be F1 or Basic and higher.");
}
if (!isFree && plan.sku?.capacity !== 1) {
  throw new Error("The API requires one worker. Existing plan scaling is not changed; choose a single-worker plan.");
}
if (!plan.location || !plan.id) throw new Error("The App Service plan has no location or resource ID.");
console.log(`${plan.location}\t${isFree ? "false" : "true"}\t${plan.id}`);
JS
)"
IFS=$'\t' read -r LOCATION ALWAYS_ON PLAN_ID <<< "$PLAN_CONFIGURATION"
echo "Configuring two Linux apps on $PLAN in $LOCATION. Existing plan settings are not changed."
APPS="$(az webapp list --resource-group "$RESOURCE_GROUP" --query '[].name' --output tsv)"
for app in "$AZURE_WEB_APP_NAME" "$AZURE_API_APP_NAME"; do
  if grep -Fxq "$app" <<< "$APPS"; then
    APP_PLAN_ID="$(az webapp show --name "$app" --resource-group "$RESOURCE_GROUP" \
      --query 'serverFarmId || properties.serverFarmId' --output tsv)"
    if [[ "${APP_PLAN_ID,,}" != "${PLAN_ID,,}" ]]; then
      echo "App $app belongs to another plan. No apps have been changed; choose different app names." >&2
      exit 1
    fi
  fi
done
if ! grep -Fxq "$AZURE_WEB_APP_NAME" <<< "$APPS"; then
  az webapp create --name "$AZURE_WEB_APP_NAME" --resource-group "$RESOURCE_GROUP" \
    --plan "$PLAN" --runtime "$NODE_RUNTIME" --output none
fi
if ! grep -Fxq "$AZURE_API_APP_NAME" <<< "$APPS"; then
  az webapp create --name "$AZURE_API_APP_NAME" --resource-group "$RESOURCE_GROUP" \
    --plan "$PLAN" --runtime 'DOTNETCORE:10.0' --output none
fi
WEB_HOST="$(az webapp show --name "$AZURE_WEB_APP_NAME" --resource-group "$RESOURCE_GROUP" \
  --query 'defaultHostName || properties.defaultHostName' --output tsv)"
API_HOST="$(az webapp show --name "$AZURE_API_APP_NAME" --resource-group "$RESOURCE_GROUP" \
  --query 'defaultHostName || properties.defaultHostName' --output tsv)"
if [[ -z "$WEB_HOST" || -z "$API_HOST" || "$WEB_HOST" == null || "$API_HOST" == null ]]; then
  echo "Azure did not return both apps' default hostnames. Cannot configure URLs or CORS." >&2
  exit 1
fi
WEB_URL="https://$WEB_HOST"
API_URL="https://$API_HOST"

az webapp update --name "$AZURE_WEB_APP_NAME" --resource-group "$RESOURCE_GROUP" --https-only true --output none
az webapp update --name "$AZURE_API_APP_NAME" --resource-group "$RESOURCE_GROUP" --https-only true --output none
HEALTH_CHECK_ARGS=()
if [[ "$ALWAYS_ON" == true ]]; then
  HEALTH_CHECK_ARGS=(--generic-configurations '{"healthCheckPath":"/health"}')
else
  HEALTH_CHECK_ARGS=(--generic-configurations '{"healthCheckPath":""}')
  echo "F1: Always On and platform health monitoring are disabled. Cold starts and resource quotas apply."
fi
az webapp config set --name "$AZURE_WEB_APP_NAME" --resource-group "$RESOURCE_GROUP" \
  --always-on "$ALWAYS_ON" --linux-fx-version "${NODE_RUNTIME/:/|}" --startup-file 'node server.js' --output none
az webapp config set --name "$AZURE_API_APP_NAME" --resource-group "$RESOURCE_GROUP" \
  --always-on "$ALWAYS_ON" --linux-fx-version 'DOTNETCORE|10.0' --startup-file 'dotnet Quzzler.Api.dll' \
  "${HEALTH_CHECK_ARGS[@]}" --output none
az webapp config appsettings delete --name "$AZURE_WEB_APP_NAME" --resource-group "$RESOURCE_GROUP" \
  --setting-names WEBSITE_RUN_FROM_PACKAGE --output none
az webapp config appsettings set --name "$AZURE_WEB_APP_NAME" --resource-group "$RESOURCE_GROUP" \
  --settings NODE_ENV=production HOSTNAME=0.0.0.0 SCM_DO_BUILD_DURING_DEPLOYMENT=false ENABLE_ORYX_BUILD=false --output none
node - "$TEMP_DIR/api-settings.json" "$WEB_URL" <<'JS'
const fs = require("node:fs");
const [file, webUrl] = process.argv.slice(2);
const settings = JSON.parse(fs.readFileSync(file, "utf8"));
settings.AllowedOrigins__0 = webUrl;
fs.writeFileSync(file, JSON.stringify(settings));
JS
az webapp config appsettings set --name "$AZURE_API_APP_NAME" --resource-group "$RESOURCE_GROUP" \
  --settings "@$TEMP_DIR/api-settings.json" --output none

echo "Configuring managed identity and GitHub OIDC."
az identity create --name "$IDENTITY" --resource-group "$RESOURCE_GROUP" --location "$LOCATION" --output none
CLIENT_ID="$(az identity show --name "$IDENTITY" --resource-group "$RESOURCE_GROUP" \
  --query 'clientId || properties.clientId' --output tsv)"
PRINCIPAL_ID="$(az identity show --name "$IDENTITY" --resource-group "$RESOURCE_GROUP" \
  --query 'principalId || properties.principalId' --output tsv)"
if [[ -z "$CLIENT_ID" || -z "$PRINCIPAL_ID" || "$CLIENT_ID" == null || "$PRINCIPAL_ID" == null ]]; then
  echo "Azure did not return the managed identity's client and principal IDs. Cannot configure GitHub authentication." >&2
  exit 1
fi
LEGACY_SUBJECT="repo:$REPOSITORY:ref:refs/heads/master"
FEDERATED="$(az identity federated-credential list --identity-name "$IDENTITY" --resource-group "$RESOURCE_GROUP" \
  --output json)"
FEDERATED_STATUS="$(node - "$FEDERATED" "$SUBJECT" "$LEGACY_SUBJECT" <<'JS'
const [json, subject, legacySubject] = process.argv.slice(2);
if (!json.trim()) throw new Error("Azure did not return a JSON list of federated credentials.");
const credentials = JSON.parse(json);
if (!Array.isArray(credentials)) throw new Error("Azure returned an unexpected federated credential list format.");
const existing = credentials.find((credential) => credential?.name === "github-master");
if (!existing) {
  console.log("missing");
} else {
  const credential = existing.properties ?? existing;
  if (credential.issuer !== "https://token.actions.githubusercontent.com" ||
      !credential.audiences?.includes("api://AzureADTokenExchange")) {
    throw new Error("The existing identity has different trust settings. Choose a different AZURE_IDENTITY_NAME.");
  }
  if (credential.subject === subject) {
    console.log("existing");
  } else if (credential.subject === legacySubject) {
    console.log("migrate");
  } else {
    throw new Error("The existing identity trusts a different subject. Choose a different AZURE_IDENTITY_NAME.");
  }
}
JS
)"
if [[ "$FEDERATED_STATUS" == missing ]]; then
  az identity federated-credential create --name github-master --identity-name "$IDENTITY" \
    --resource-group "$RESOURCE_GROUP" --issuer https://token.actions.githubusercontent.com \
    --subject "$SUBJECT" --audiences api://AzureADTokenExchange --output none
elif [[ "$FEDERATED_STATUS" == migrate ]]; then
  echo "Updating github-master to the immutable owner/repository subject."
  az identity federated-credential update --name github-master --identity-name "$IDENTITY" \
    --resource-group "$RESOURCE_GROUP" --subject "$SUBJECT" --output none
fi
for app in "$AZURE_WEB_APP_NAME" "$AZURE_API_APP_NAME"; do
  SCOPE="/subscriptions/$AZURE_SUBSCRIPTION_ID/resourceGroups/$RESOURCE_GROUP/providers/Microsoft.Web/sites/$app"
  ASSIGNMENTS="$(az role assignment list --scope "$SCOPE" \
    --query "[?principalId=='$PRINCIPAL_ID' && roleDefinitionName=='Website Contributor'].id" --output tsv)"
  if [[ -z "$ASSIGNMENTS" ]]; then
    az role assignment create --assignee-object-id "$PRINCIPAL_ID" --assignee-principal-type ServicePrincipal \
      --role 'Website Contributor' --scope "$SCOPE" --output none
  fi
done

gh secret set AZURE_CLIENT_ID --repo "$REPOSITORY" --body "$CLIENT_ID"
gh secret set AZURE_TENANT_ID --repo "$REPOSITORY" --body "$TENANT_ID"
gh secret set AZURE_SUBSCRIPTION_ID --repo "$REPOSITORY" --body "$AZURE_SUBSCRIPTION_ID"
gh variable set AZURE_WEB_APP_NAME --repo "$REPOSITORY" --body "$AZURE_WEB_APP_NAME"
gh variable set AZURE_API_APP_NAME --repo "$REPOSITORY" --body "$AZURE_API_APP_NAME"
gh variable set AZURE_RESOURCE_GROUP --repo "$REPOSITORY" --body "$RESOURCE_GROUP"
gh variable set AZURE_WEB_URL --repo "$REPOSITORY" --body "$WEB_URL"
gh variable set AZURE_API_URL --repo "$REPOSITORY" --body "$API_URL"
gh variable set NEXT_PUBLIC_SITE_URL --repo "$REPOSITORY" --body "$WEB_URL"
gh variable set NEXT_PUBLIC_API_BASE_URL --repo "$REPOSITORY" --body "$API_URL"
while IFS=$'\t' read -r name value; do
  gh variable set "$name" --repo "$REPOSITORY" --body "$value"
done < "$TEMP_DIR/public-config.tsv"

echo "Configured web: $WEB_URL"
echo "Configured API: $API_URL"
echo "Commit the workflows and push to master to deploy. New Azure role assignments may need a few minutes."

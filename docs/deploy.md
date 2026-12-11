# Despliegue

AgendaClinic se ejecuta de tres formas: con Docker en local, en la demo pública de Azure (capa gratuita) o desde Visual Studio (ver README).

## 1. Docker en local

Requiere Docker Desktop.

```powershell
docker compose up --build
```

- Levanta la API, con el cliente web incluido, en <http://localhost:8080>, más un SQL Server 2022 en contenedor.
- La base se crea y se siembra sola: catálogo, usuarios demo y citas de los próximos días.
- Inicie sesión con cualquier botón de la pantalla de login. La contraseña es `Demo2026!`.
- Swagger queda en <http://localhost:8080/swagger> y FHIR en <http://localhost:8080/fhir/metadata>.
- `docker compose down --volumes` borra todo.

Las claves de `docker-compose.yml` sirven solo en local. Para cambiarlas, cree un archivo `.env` con `SQL_PASSWORD=...` y `JWT_SIGNING_KEY=...` (mínimo 32 caracteres).

## 2. Demo pública en Azure (gratis)

| Recurso | SKU | Límite gratuito |
|---|---|---|
| App Service plan Linux | **F1** | 60 min de CPU al día, sin *Always On*: la primera visita tras un rato inactivo tarda unos segundos |
| Azure SQL Database serverless | **Oferta gratuita** | 100 000 s de vCore y 32 GB al mes. Se pausa tras 60 min sin uso y, si se agota el cupo, se pausa en vez de cobrar |

- La infraestructura está en [`infra/main.bicep`](../infra/main.bicep).
- El despliegue lo hace [`.github/workflows/deploy.yml`](../.github/workflows/deploy.yml) cada vez que CI pasa en `main`.
- Se autentica con **OpenID Connect**, así que en GitHub no se guarda ninguna contraseña de Azure.

### Pasos (una sola vez)

Requisitos: una cuenta de Azure, [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli) y [GitHub CLI](https://cli.github.com/). Los comandos son de PowerShell.

**1. Iniciar sesión y elegir la región.** No todas las suscripciones pueden crear servidores SQL en todas las regiones: Azure for Students, por ejemplo, solo permite cinco regiones y en varias de ellas SQL está restringido. Este comando muestra, para cada región que permite la política de la suscripción, si acepta servidores SQL nuevos (`Available`) o no (`Visible` con un motivo):

```powershell
az login
$sub = az account show --query id -o tsv
$allowed = az policy assignment list --query "[].parameters.listOfAllowedLocations.value[]" -o tsv
if (-not $allowed) { $allowed = "eastus2", "eastus", "westus2", "centralus" }   # sin política de regiones
foreach ($loc in $allowed) {
  $c = az rest --method get --url "https://management.azure.com/subscriptions/$sub/providers/Microsoft.Sql/locations/$loc/capabilities?api-version=2023-08-01-preview" | ConvertFrom-Json
  "{0,-16} {1}  {2}" -f $loc, $c.status, $c.reason
}
```

Use una región que diga `Available`. Con Azure for Students (diciembre de 2026) la única fue `chilecentral`, que también ofrece F1 Linux.

```powershell
$rg = "rg-agendaclinic"
$location = "chilecentral"   # la región Available del paso anterior
az group create --name $rg --location $location
```

Si un despliegue falla, borre el grupo (`az group delete --name $rg --yes`) antes de reintentar en otra región: los recursos fallidos quedan registrados con su región y bloquean el mismo nombre en otra.

**2. Crear la infraestructura.** Las dos claves se generan al azar y no hace falta guardarlas: viven solo en la configuración de la Web App.

```powershell
function New-Secret([int]$size) { $b = New-Object byte[] $size; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); [Convert]::ToBase64String($b) -replace "[+/=]", "" }
$sqlPassword = "Aa1!" + (New-Secret 24)
$jwtKey = New-Secret 48
$out = az deployment group create --resource-group $rg --template-file infra/main.bicep `
  --parameters sqlAdminPassword=$sqlPassword jwtSigningKey=$jwtKey `
  --query properties.outputs | ConvertFrom-Json
$app = $out.webAppName.value
$out.url.value
```

Si el despliegue falla con `Provisioning of free limit database is not supported`, la región no tiene la oferta gratuita de SQL (le pasa a `chilecentral`). Repita el mismo comando agregando `databaseTier=Basic` a `--parameters`: crea una base Basic (5 DTU, 2 GB, unos USD 5 al mes, que cubre el crédito de Azure for Students) que además nunca se pausa. Lo que ya se creó se reutiliza.

Si el nombre por defecto no le gusta, agregue `appName=<nombre-unico>` a `--parameters`. Debe ser único en todo Azure.

**3. Identidad para GitHub Actions (OIDC).** Se usa una identidad administrada (*user-assigned managed identity*) que solo puede publicar en esta Web App. Su credencial federada confía únicamente en el *environment* `demo` de este repositorio. A diferencia de un *app registration*, no necesita permisos en el directorio (Microsoft Entra), así que funciona también en cuentas de universidad: basta con ser Owner de la suscripción.

```powershell
$repo = "maocastro13/agendaclinic"
az provider register --namespace Microsoft.ManagedIdentity --wait
az identity create --resource-group $rg --name agendaclinic-deploy --location eastus | Out-Null
$clientId = az identity show --resource-group $rg --name agendaclinic-deploy --query clientId -o tsv
$principalId = az identity show --resource-group $rg --name agendaclinic-deploy --query principalId -o tsv
$webId = az webapp show --resource-group $rg --name $app --query id -o tsv
az role assignment create --assignee-object-id $principalId --assignee-principal-type ServicePrincipal --role "Website Contributor" --scope $webId
$owner, $name = $repo.Split("/")
$ownerId = gh api "repos/$repo" --jq .owner.id
$repoId = gh api "repos/$repo" --jq .id
$subject = "repo:${owner}@${ownerId}/${name}@${repoId}:environment:demo"
az identity federated-credential create --resource-group $rg --identity-name agendaclinic-deploy --name github-demo `
  --issuer "https://token.actions.githubusercontent.com" --subject $subject --audiences "api://AzureADTokenExchange"
```

El *subject* lleva los IDs numéricos del dueño y del repositorio (`repo:maocastro13@108510455/agendaclinic@1490617526:environment:demo`), que es el formato con el que GitHub firma hoy los tokens OIDC. Con el formato antiguo (`repo:maocastro13/agendaclinic:environment:demo`) el login falla con `AADSTS700213: No matching federated identity record found`. Si eso pasa, compare el subject del error con el de la credencial y corríjalo con `az identity federated-credential update` y los mismos parámetros.

La identidad va en `eastus` (permitida por la política de Azure for Students) porque las credenciales federadas no están disponibles en todas las regiones. Puede estar en otra región que la Web App.

**4. Variables del repositorio.** Ninguna es secreta: son identificadores.

```powershell
gh api --method PUT "repos/$repo/environments/demo" | Out-Null
gh variable set AZURE_CLIENT_ID --repo $repo --body $clientId
gh variable set AZURE_TENANT_ID --repo $repo --body (az account show --query tenantId -o tsv)
gh variable set AZURE_SUBSCRIPTION_ID --repo $repo --body (az account show --query id -o tsv)
gh variable set AZURE_WEBAPP_NAME --repo $repo --body $app
```

**5. Primer despliegue.** Después, cada merge a `main` con CI en verde despliega solo.

```powershell
gh workflow run deploy.yml --repo $repo
gh run watch --repo $repo
```

> **Error `Site Disabled (CODE: 403)` o página "Error 403 - This web app is stopped".** El plan F1 da 60 minutos de CPU al día. Mientras la app no tiene código, el comando de arranque (`dotnet AgendaClinic.Api.dll`) falla y el contenedor se reinicia en bucle hasta agotar el cupo (`az webapp show ... --query state` dice `QuotaExceeded`). Con el cupo agotado tampoco se puede desplegar. Para salir sin esperar al día siguiente, suba el plan a B1 unos minutos (cuesta centavos del crédito de estudiante), despliegue y vuelva a F1:
>
> ```powershell
> az appservice plan update --resource-group $rg --name "$app-plan" --sku B1
> gh workflow run deploy.yml --repo $repo
> # cuando el deploy y /health/ready estén bien:
> az appservice plan update --resource-group $rg --name "$app-plan" --sku F1
> ```
>
> Con el código ya desplegado, la app arranca bien y no vuelve a agotar el cupo con el tráfico normal de la demo.

### Qué verificar

- `https://<app>.azurewebsites.net/health/ready` responde `Healthy`.
  - La primera vez puede tardar 1–2 minutos: el plan F1 arranca en frío y la base se despierta de la pausa.
  - Mientras tanto, la pantalla de login muestra "Despertando la base de datos…".
- **Login:** entre con "Recepción Chicó" en una pestaña y con "Recepción Usaquén" en otra. Una cita reservada en una aparece al instante en la otra.
- **Zona horaria:** el servidor corre en UTC, pero las citas se ven en hora de Bogotá. Todo pasa por `IClinicClock`, que convierte a `America/Bogota`. `/fhir/metadata` muestra la fecha con `-05:00`.

### Mantenimiento de la demo

- **Reinicio diario:** a las 03:00, hora de Bogotá (`Demo__DailyResetHour`), la demo borra las citas, los bloqueos importados y los pacientes creados por visitantes. También desbloquea las cuentas y vuelve a sembrar citas desde el día siguiente.
- **Recordatorios:** van a la bandeja de salida; no se envía ningún correo ni SMS.
- **Para borrar todo:** `az group delete --name rg-agendaclinic`. También borra la identidad administrada `agendaclinic-deploy`.

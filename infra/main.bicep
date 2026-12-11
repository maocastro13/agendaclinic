// AgendaClinic public demo on Azure's free tiers:
//   - App Service plan F1 (Linux) + Web App running .NET 10 (API + Blazor client, one origin)
//   - Azure SQL Database serverless with the free offer (auto-pauses when the monthly free limit is used)
// Deploy once per resource group (see docs/deploy.md):
//   az deployment group create -g <rg> -f infra/main.bicep -p sqlAdminPassword=<...> jwtSigningKey=<...>

@description('Azure region. Defaults to the resource group location.')
param location string = resourceGroup().location

@description('Azure region of the SQL server and database. Defaults to location; set it when that region is not accepting new SQL servers.')
param sqlLocation string = location

@description('Globally unique name of the Web App (becomes <name>.azurewebsites.net).')
@minLength(2)
@maxLength(60)
param appName string = 'agendaclinic-${uniqueString(resourceGroup().id)}'

@description('SQL administrator login.')
param sqlAdminLogin string = 'agendaclinic'

@description('SQL administrator password (12+ characters, three of: upper, lower, digit, symbol).')
@secure()
@minLength(12)
param sqlAdminPassword string

@description('HMAC key that signs the JWT access tokens (32+ characters).')
@secure()
@minLength(32)
param jwtSigningKey string

@description('Clinic time zone hour (0-23) at which the demo data is reset every night.')
@minValue(0)
@maxValue(23)
param demoResetHour int = 3

@description('FreeServerless: serverless database with the free offer (not offered in every region). Basic: 5 DTU / 2 GB, about USD 5 a month, never pauses.')
@allowed([
  'FreeServerless'
  'Basic'
])
param databaseTier string = 'FreeServerless'

var sqlServerName = '${appName}-sql'
var databaseName = 'AgendaClinic'

resource plan 'Microsoft.Web/serverfarms@2024-04-01' = {
  name: '${appName}-plan'
  location: location
  kind: 'linux'
  sku: {
    name: 'F1'
    tier: 'Free'
  }
  properties: {
    reserved: true // Linux
  }
}

resource sqlServer 'Microsoft.Sql/servers@2023-08-01-preview' = {
  name: sqlServerName
  location: sqlLocation
  properties: {
    administratorLogin: sqlAdminLogin
    administratorLoginPassword: sqlAdminPassword
    minimalTlsVersion: '1.2'
    publicNetworkAccess: 'Enabled'
  }
}

// Lets Azure services (the Web App) reach the server; no other public IP is allowed.
resource allowAzureServices 'Microsoft.Sql/servers/firewallRules@2023-08-01-preview' = {
  parent: sqlServer
  name: 'AllowAllWindowsAzureIps'
  properties: {
    startIpAddress: '0.0.0.0'
    endIpAddress: '0.0.0.0'
  }
}

// Free offer: 100,000 vCore seconds and 32 GB per month; when used up the database pauses instead of billing.
resource database 'Microsoft.Sql/servers/databases@2023-08-01-preview' = {
  parent: sqlServer
  name: databaseName
  location: sqlLocation
  sku: databaseTier == 'Basic'
    ? {
        name: 'Basic'
        tier: 'Basic'
      }
    : {
        name: 'GP_S_Gen5_2'
        tier: 'GeneralPurpose'
        family: 'Gen5'
        capacity: 2
      }
  properties: databaseTier == 'Basic'
    ? {
        maxSizeBytes: 2147483648
        zoneRedundant: false
      }
    : {
        autoPauseDelay: 60
        minCapacity: json('0.5')
        maxSizeBytes: 34359738368
        useFreeLimit: true
        freeLimitExhaustionBehavior: 'AutoPause'
        zoneRedundant: false
      }
}

resource web 'Microsoft.Web/sites@2024-04-01' = {
  name: appName
  location: location
  kind: 'app,linux'
  properties: {
    serverFarmId: plan.id
    httpsOnly: true
    siteConfig: {
      linuxFxVersion: 'DOTNETCORE|10.0'
      appCommandLine: 'dotnet AgendaClinic.Api.dll'
      alwaysOn: false // not available on F1
      webSocketsEnabled: true // SignalR
      http20Enabled: true
      ftpsState: 'Disabled'
      minTlsVersion: '1.2'
      appSettings: [
        { name: 'ASPNETCORE_ENVIRONMENT', value: 'Demo' }
        // TLS ends at the App Service front end; trust its X-Forwarded-* headers so HTTPS redirection and HSTS work.
        { name: 'ASPNETCORE_FORWARDEDHEADERS_ENABLED', value: 'true' }
        { name: 'Jwt__SigningKey', value: jwtSigningKey }
        { name: 'Demo__DailyResetHour', value: string(demoResetHour) }
      ]
      connectionStrings: [
        {
          // Read by ASP.NET as ConnectionStrings:AgendaClinic. Generous timeouts: a paused database takes ~1 minute to resume.
          name: 'AgendaClinic'
          type: 'SQLAzure'
          connectionString: 'Server=tcp:${sqlServer.properties.fullyQualifiedDomainName},1433;Database=${databaseName};User ID=${sqlAdminLogin};Password=${sqlAdminPassword};Encrypt=True;TrustServerCertificate=False;Connect Timeout=90;ConnectRetryCount=6;ConnectRetryInterval=10'
        }
      ]
    }
  }
}

@description('Web App name (GitHub variable AZURE_WEBAPP_NAME).')
output webAppName string = web.name

@description('Public URL of the demo.')
output url string = 'https://${web.properties.defaultHostName}'

@description('SQL server host name.')
output sqlServerFqdn string = sqlServer.properties.fullyQualifiedDomainName

targetScope = 'resourceGroup'

@description('Azure region for all resources')
param location string = 'swedencentral'

@description('SQL Server administrator login')
param sqlAdminLogin string = 'boutiqueadmin'

@secure()
@description('SQL Server administrator password')
param sqlAdminPassword string

@secure()
@description('Shared JWT signing key used by every API')
param jwtSecretKey string

@secure()
@description('GitHub PAT with read:packages scope, used by Container Apps to pull private GHCR images')
param ghcrPat string

@description('GitHub username that owns the GHCR packages')
param ghcrUsername string = 'LeuzThiam'

@description('Adresse Gmail utilisee comme compte SMTP pour les emails de confirmation')
param smtpUsername string

@secure()
@description('Mot de passe d\'application Gmail (jamais le vrai mot de passe du compte)')
param smtpPassword string

@secure()
@description('Clé partagée protégeant les endpoints internes de stock entre Catalog.Api et Ordering.Api (Issue #62)')
param internalApiKey string

var sqlServerName = 'sql-boutiqueenligne-dev'
var keyVaultName = 'kv-boutiqueenligne-dev'
var catalogWebAppName = 'app-boutiqueenligne-catalog-dev'
var logAnalyticsWorkspaceName = 'workspace-rgboutiqueenlignedevn8fo'

// Key Vault Secrets User (rôle de lecture uniquement sur le plan de données)
var keyVaultSecretsUserRoleId = '4633458b-17de-408a-b874-0445c86b69e6'

module sql 'modules/sql.bicep' = {
  name: 'sql-deployment'
  params: {
    location: location
    serverName: sqlServerName
    administratorLogin: sqlAdminLogin
    administratorPassword: sqlAdminPassword
  }
}

var catalogConnectionString = 'Server=tcp:${sql.outputs.sqlServerFqdn},1433;Database=sqldb-catalog-dev;User ID=${sqlAdminLogin};Password=${sqlAdminPassword};Encrypt=true;'
var identityConnectionString = 'Server=tcp:${sql.outputs.sqlServerFqdn},1433;Database=sqldb-identity-dev;User ID=${sqlAdminLogin};Password=${sqlAdminPassword};Encrypt=true;'
var orderingConnectionString = 'Server=tcp:${sql.outputs.sqlServerFqdn},1433;Database=sqldb-ordering-dev;User ID=${sqlAdminLogin};Password=${sqlAdminPassword};Encrypt=true;'

module keyVault 'modules/keyvault.bicep' = {
  name: 'keyvault-deployment'
  params: {
    location: location
    keyVaultName: keyVaultName
    jwtSecretKey: jwtSecretKey
    catalogConnectionString: catalogConnectionString
    identityConnectionString: identityConnectionString
    orderingConnectionString: orderingConnectionString
    internalApiKey: internalApiKey
  }
}

module monitoring 'modules/monitoring.bicep' = {
  name: 'monitoring-deployment'
  params: {
    location: location
    appInsightsName: 'appi-boutiqueenligne-dev'
    logAnalyticsWorkspaceName: logAnalyticsWorkspaceName
    dailyQuotaGb: 1
  }
}

module appService 'modules/appService.bicep' = {
  name: 'appservice-deployment'
  params: {
    location: location
    planName: 'plan-boutiqueenligne-dev'
    webAppName: catalogWebAppName
    keyVaultUri: keyVault.outputs.keyVaultUri
    appInsightsConnectionString: monitoring.outputs.connectionString
  }
}

// Référence le vault déjà déployé pour accorder à l'identité managée du Web App
// un accès en lecture aux secrets. Ça doit être une ressource séparée (pas un
// paramètre du module keyvault) parce que ça dépend du principalId d'appService,
// alors qu'appService lui-même dépend de l'URI du vault — mettre ça dans
// keyvault.bicep créerait une dépendance circulaire.
resource keyVaultExisting 'Microsoft.KeyVault/vaults@2023-07-01' existing = {
  name: keyVaultName
  dependsOn: [
    keyVault
  ]
}

resource catalogAppKeyVaultAccess 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  // Cette attribution de rôle existe déjà réellement (créée manuellement en step 3,
  // via `az role assignment create`, avant que ce Bicep n'existe) — on reprend son
  // GUID exact pour que le déploiement l'adopte au lieu d'en créer une deuxième en
  // double (Azure refuse deux attributions identiques pour le même principal+rôle+
  // scope de toute façon : erreur "RoleAssignmentExists").
  name: '2096f291-92f3-4373-9e39-ea0d90a5c37f'
  scope: keyVaultExisting
  properties: {
    principalId: appService.outputs.principalId
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', keyVaultSecretsUserRoleId)
    principalType: 'ServicePrincipal'
  }
}

module containerApps 'modules/containerApps.bicep' = {
  name: 'containerapps-deployment'
  params: {
    location: location
    environmentName: 'cae-boutiqueenligne-dev'
    ghcrUsername: ghcrUsername
    ghcrPat: ghcrPat
    jwtSecretKey: jwtSecretKey
    identityConnectionString: identityConnectionString
    orderingConnectionString: orderingConnectionString
    catalogApiUrl: 'https://${appService.outputs.defaultHostName}'
    smtpUsername: smtpUsername
    smtpPassword: smtpPassword
    internalApiKey: internalApiKey
    // Réutilise le workspace Log Analytics auto-créé par Azure lors de la
    // création CLI initiale du Container Apps Environment, au lieu d'en créer
    // un deuxième en double.
    existingLogAnalyticsWorkspaceName: logAnalyticsWorkspaceName
  }
}

output catalogApiUrl string = 'https://${appService.outputs.defaultHostName}'
output identityApiUrl string = 'https://${containerApps.outputs.identityAppFqdn}'
output orderingApiUrl string = 'https://${containerApps.outputs.orderingAppFqdn}'
output gatewayUrl string = 'https://${containerApps.outputs.gatewayAppFqdn}'
output webUrl string = 'https://${containerApps.outputs.webAppFqdn}'

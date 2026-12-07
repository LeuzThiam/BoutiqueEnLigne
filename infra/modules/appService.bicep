@description('Azure region for the App Service resources')
param location string

@description('App Service Plan name')
param planName string

@description('Web App name (globally unique, forms the *.azurewebsites.net hostname)')
param webAppName string

@description('Key Vault URI (e.g. https://kv-name.vault.azure.net/), used to build Key Vault reference app settings')
param keyVaultUri string

resource plan 'Microsoft.Web/serverfarms@2023-12-01' = {
  name: planName
  location: location
  sku: {
    name: 'F1'
    tier: 'Free'
  }
  kind: 'linux'
  properties: {
    reserved: true
  }
}

resource webApp 'Microsoft.Web/sites@2023-12-01' = {
  name: webAppName
  location: location
  // L'identité managée assignée par le système permet à ce Web App de s'authentifier
  // auprès de Key Vault sans aucune credential stockée ; l'accès est accordé via une
  // attribution de rôle dans main.bicep, une fois cette ressource (et son principalId) créée.
  identity: {
    type: 'SystemAssigned'
  }
  properties: {
    serverFarmId: plan.id
    siteConfig: {
      linuxFxVersion: 'DOTNETCORE|10.0'
      alwaysOn: false // non supporté sur le tier gratuit F1
      appSettings: [
        {
          name: 'Jwt__SecretKey'
          value: '@Microsoft.KeyVault(SecretUri=${keyVaultUri}secrets/Jwt--SecretKey/)'
        }
      ]
      connectionStrings: [
        {
          name: 'DefaultConnection'
          connectionString: '@Microsoft.KeyVault(SecretUri=${keyVaultUri}secrets/ConnectionStrings--DefaultConnection/)'
          type: 'SQLAzure'
        }
      ]
    }
  }
}

output principalId string = webApp.identity.principalId
output webAppName string = webApp.name
output defaultHostName string = webApp.properties.defaultHostName

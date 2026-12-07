@description('Azure region')
param location string

@description('Nom de la ressource Application Insights')
param appInsightsName string

@description('Nom du workspace Log Analytics existant à utiliser comme backend (workspace-based Application Insights)')
param logAnalyticsWorkspaceName string

@description('Plafond d\'ingestion quotidien en Go — garantit un cout maximal fixe peu importe le volume reel de logs/telemetrie, independamment du detail exact du tier gratuit')
param dailyQuotaGb int = 1

// Mise a jour idempotente du workspace existant (meme nom/sku/retention que
// cree par Container Apps en step 5) pour y ajouter le plafond de securite.
resource logAnalyticsWorkspace 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: logAnalyticsWorkspaceName
  location: location
  properties: {
    sku: {
      name: 'PerGB2018'
    }
    retentionInDays: 30
    workspaceCapping: {
      dailyQuotaGb: dailyQuotaGb
    }
  }
}

resource appInsights 'Microsoft.Insights/components@2020-02-02' = {
  name: appInsightsName
  location: location
  kind: 'web'
  properties: {
    Application_Type: 'web'
    WorkspaceResourceId: logAnalyticsWorkspace.id
    IngestionMode: 'LogAnalytics'
  }
}

output connectionString string = appInsights.properties.ConnectionString
output appInsightsName string = appInsights.name

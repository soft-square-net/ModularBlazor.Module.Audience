<#
  Runs the browser lab. Needs, beside this repository (all main, built or not as noted):
    ..\Module.Site       a checkout: its AudiencePageDump test writes the real pages the lab serves
    ..\Platform          a checkout with MudTail's built bundles (modules/client/UI.MudTail/wwwroot/js/plugins), preview.35 or later
  Override with -Site, -Plugins (the folder with mudtail.ads.site.js and mudtail.prebid.js).
  First time: npm install, and a Chromium (npx playwright install chromium) unless one is already installed.
#>
param(
  [string]$Site = (Join-Path $PSScriptRoot '..\..\Module.Site'),
  [string]$Plugins = (Join-Path $PSScriptRoot '..\..\Platform\modules\client\UI.MudTail\wwwroot\js\plugins')
)
$ErrorActionPreference = 'Stop'
$pages = Join-Path $PSScriptRoot 'pages'
$env:SITE_LAB_PAGES_DIR = $pages
dotnet test (Join-Path $Site 'tests\WebApi.Modules.Site.UnitTests') --filter AudiencePageDump --nologo -v:q
if ($LASTEXITCODE -ne 0) { throw 'Could not write the Site pages (does Module.Site contain tests/.../AudiencePageDump.cs?)' }
$env:MUDTAIL_PLUGINS_DIR = (Resolve-Path $Plugins).Path
Push-Location $PSScriptRoot
try { npx playwright test } finally { Pop-Location }

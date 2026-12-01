param(
    [string]$OutputRoot = "",
    [string]$Configuration = "Release",
    # API host (without /api) that serves /sitemap.xml and /robots.txt. They are copied into the
    # storefront root so crawlers get them from the canonical host with no cross-host redirect.
    [string]$SeoSourceUrl = "https://idealweight-001-site1.ftempurl.com",
    [switch]$SkipApi,
    [switch]$SkipEnglish,
    [switch]$SkipSeoFiles
)

$ErrorActionPreference = "Stop"
$modernizationRoot = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($OutputRoot)) {
    $OutputRoot = Join-Path $modernizationRoot "publish\smarterasp"
}

$apiOut = Join-Path $OutputRoot "api"
$webOut = Join-Path $OutputRoot "web"
$apiProject = Join-Path $modernizationRoot "backend\src\IdealWeightNutrition.Api\IdealWeightNutrition.Api.csproj"
$frontendRoot = Join-Path $modernizationRoot "frontend"
$webConfig = Join-Path $frontendRoot "deploy\smarterasp\web.config"

if (-not $SkipApi) {
    Write-Host "Publishing API to $apiOut"
    if (Test-Path $apiOut) { Remove-Item -Recurse -Force $apiOut }
    dotnet publish $apiProject -c $Configuration -o $apiOut /p:UseAppHost=false
    if ($LASTEXITCODE -ne 0) { throw "API publish failed." }
}

Write-Host "Building Angular storefront (static prerender; needs the live API for catalogue data)"
Push-Location $frontendRoot
try {
    if (-not (Test-Path "node_modules")) {
        npm ci
        if ($LASTEXITCODE -ne 0) { throw "npm ci failed." }
    }

    # Arabic (default language, clean URLs)
    npm run build:smarterasp
    if ($LASTEXITCODE -ne 0) { throw "Angular build (ar) failed." }
    npm run verify:prerender
    if ($LASTEXITCODE -ne 0) { throw "Prerender SEO check (ar) failed - a page was built with missing data or noindex. Fix and re-run." }
    $browserDist = Join-Path $frontendRoot "dist\ideal-weight-nutrition-web\browser"
    if (-not (Test-Path (Join-Path $browserDist "index.csr.html"))) {
        throw "Build output missing index.csr.html: $browserDist"
    }

    Write-Host "Copying storefront to $webOut"
    if (Test-Path $webOut) { Remove-Item -Recurse -Force $webOut }
    New-Item -ItemType Directory -Path $webOut | Out-Null
    Copy-Item -Path (Join-Path $browserDist "*") -Destination $webOut -Recurse -Force
    Copy-Item -Path $webConfig -Destination (Join-Path $webOut "web.config") -Force

    # English alternates (served by web.config for ?culture=en)
    if (-not $SkipEnglish) {
        npm run build:smarterasp:en
        if ($LASTEXITCODE -ne 0) { throw "Angular build (en) failed." }
        npm run verify:prerender:en
        if ($LASTEXITCODE -ne 0) { throw "Prerender SEO check (en) failed." }
        $enDist = Join-Path $frontendRoot "dist\ideal-weight-nutrition-web-en\browser"
        $enOut = Join-Path $webOut "_en"

        # Hashed bundles: same name means same content, so they can share the root.
        Get-ChildItem -Path $enDist -File | Where-Object { $_.Extension -in ".js", ".css" } | ForEach-Object {
            $target = Join-Path $webOut $_.Name
            if (-not (Test-Path $target)) { Copy-Item $_.FullName $target }
        }

        # Prerendered English HTML only (index.html files), mirrored under /_en/.
        Get-ChildItem -Path $enDist -Recurse -File -Filter "index.html" | ForEach-Object {
            $relative = $_.FullName.Substring($enDist.Length).TrimStart('\', '/')
            $target = Join-Path $enOut $relative
            New-Item -ItemType Directory -Path (Split-Path $target -Parent) -Force | Out-Null
            Copy-Item $_.FullName $target -Force
        }
        Write-Host "English prerendered pages copied to $enOut"
    }

    if (-not (Test-Path (Join-Path $webOut "index.html"))) {
        throw "No index.html in publish output. Upload would cause IIS 403."
    }
}
finally {
    Pop-Location
}

if (-not $SkipSeoFiles) {
    foreach ($file in "sitemap.xml", "robots.txt") {
        $url = "$($SeoSourceUrl.TrimEnd('/'))/$file"
        Write-Host "Downloading $url"
        try {
            Invoke-WebRequest -Uri $url -OutFile (Join-Path $webOut $file) -UseBasicParsing
        }
        catch {
            throw "Could not download $url ($($_.Exception.Message)). Re-run with -SkipSeoFiles to publish without it."
        }
    }
    $robots = Get-Content (Join-Path $webOut "robots.txt") -Raw
    if ($robots -notmatch "Sitemap:\s*https://idealweightnutrition\.ae/sitemap\.xml") {
        Write-Warning "robots.txt does not point at https://idealweightnutrition.ae/sitemap.xml. Set SiteSettings:BaseUrl on the API (appsettings.Production.json) and re-publish the API first."
    }
}

Write-Host ""
Write-Host "Done. Upload folders:"
if (-not $SkipApi) { Write-Host "  API site root  <= $apiOut" }
Write-Host "  Web site root  <= $webOut"
Write-Host ""
Write-Host "Re-run this script (and upload web/) whenever products, blog posts, services or offers change,"
Write-Host "so prerendered pages and sitemap.xml stay current. Next: docs/DEPLOY-SMARTERASP.md and docs/SEO.md."

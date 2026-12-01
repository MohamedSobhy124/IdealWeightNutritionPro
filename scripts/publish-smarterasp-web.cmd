@echo off
rem CMD equivalent of "publish-smarterasp.ps1 -SkipApi" (for machines where PowerShell is blocked).
rem Builds the storefront (Arabic + English prerender) into publish\smarterasp\web and downloads sitemap/robots.
setlocal
set "ROOT=%~dp0.."
set "FRONT=%ROOT%\frontend"
set "WEBOUT=%ROOT%\publish\smarterasp\web"
set "SEO=https://idealweight-001-site1.ftempurl.com"

cd /d "%FRONT%" || exit /b 1
if not exist node_modules ( call npm ci || exit /b 1 )

echo === Arabic build ===
call npm run build:smarterasp || (echo Angular build ^(ar^) failed. & exit /b 1)
call npm run verify:prerender || (echo Prerender SEO check ^(ar^) failed. & exit /b 1)
set "AR=%FRONT%\dist\ideal-weight-nutrition-web\browser"
if not exist "%AR%\index.csr.html" ( echo Missing index.csr.html in %AR% & exit /b 1 )

if exist "%WEBOUT%" rmdir /s /q "%WEBOUT%"
robocopy "%AR%" "%WEBOUT%" /E /NFL /NDL /NJH /NJS >nul
if errorlevel 8 ( echo Copy failed. & exit /b 1 )
copy /y "%FRONT%\deploy\smarterasp\web.config" "%WEBOUT%\web.config" >nul

echo === English build ===
call npm run build:smarterasp:en || (echo Angular build ^(en^) failed. & exit /b 1)
call npm run verify:prerender:en || (echo Prerender SEO check ^(en^) failed. & exit /b 1)
set "EN=%FRONT%\dist\ideal-weight-nutrition-web-en\browser"
rem Hashed js/css bundles: copy only ones not already in the root.
robocopy "%EN%" "%WEBOUT%" *.js *.css /XC /XN /XO /NFL /NDL /NJH /NJS >nul
rem Prerendered English pages mirrored under _en\
robocopy "%EN%" "%WEBOUT%\_en" index.html /S /NFL /NDL /NJH /NJS >nul
if errorlevel 8 ( echo English copy failed. & exit /b 1 )

if not exist "%WEBOUT%\index.html" ( echo No index.html in output - IIS would return 403. & exit /b 1 )

echo === SEO files ===
curl -fsSL "%SEO%/sitemap.xml" -o "%WEBOUT%\sitemap.xml" || (echo Could not download sitemap.xml & exit /b 1)
curl -fsSL "%SEO%/robots.txt" -o "%WEBOUT%\robots.txt" || (echo Could not download robots.txt & exit /b 1)

echo.
echo Done. Upload the contents of: %WEBOUT%
endlocal

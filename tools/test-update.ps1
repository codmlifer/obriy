# Наскрізна перевірка на чистій машині GitHub: встановити, запустити, оновитися з локального джерела, закрити.
# «Нова» версія — той самий інсталятор під номером 99.0.0; ознака успіху — відновлений зіпсований файл.
param([Parameter(Mandatory)][string]$Setup)
$ErrorActionPreference = 'Stop'
if (-not $env:GITHUB_ACTIONS) { throw 'Цей сценарій встановлює програму, тому запускається лише на GitHub Actions.' }
$root = Join-Path $env:RUNNER_TEMP 'update-test'
$app = Join-Path $root 'app'; $data = Join-Path $root 'data'; $site = Join-Path $root 'site'
New-Item -ItemType Directory -Force $site | Out-Null
$file = Join-Path $site 'Obriy-99.0.0-setup.exe'
Copy-Item $Setup $file
@{ tag_name = 'v99.0.0'; draft = $false; prerelease = $false; assets = @(@{
  name = 'Obriy-99.0.0-setup.exe'; size = (Get-Item $file).Length; browser_download_url = 'http://127.0.0.1:8900/Obriy-99.0.0-setup.exe'
  digest = 'sha256:' + (Get-FileHash $file).Hash.ToLower() }) } | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $site 'latest.json')

function Wait-Until([string]$What, [scriptblock]$Test, [int]$Seconds = 60) {
  for ($i = 0; $i -lt $Seconds * 2; $i++) { if (& $Test) { "готово: $What"; return }; Start-Sleep -Milliseconds 500 }
  '--- діагностика ---'
  Get-Content "$data/errors.log", "$data/update.log", "$root/server.log" -Tail 40 -ErrorAction SilentlyContinue
  Get-ChildItem $data -Depth 1 -ErrorAction SilentlyContinue | ForEach-Object FullName
  Get-Process | Where-Object { $_.MainWindowTitle -or $_.Name -like 'Obriy*' } | ForEach-Object { "$($_.Name) $($_.Id) «$($_.MainWindowTitle)»" }
  (Get-ChildItem "${env:ProgramFiles(x86)}/Microsoft/EdgeWebView/Application" -ErrorAction SilentlyContinue).Name
  throw "Не дочекалися: $What"
}
$server = Start-Process python -ArgumentList '-m', 'http.server', '8900', '--bind', '127.0.0.1', '-d', $site -PassThru -RedirectStandardError "$root/server.log"
try {
  $install = Start-Process $Setup -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/DIR=`"$app`"" -PassThru -Wait
  if ($install.ExitCode) { throw "Інсталятор завершився з кодом $($install.ExitCode)" }
  if ((Get-ItemProperty 'HKCU:\Software\RegisteredApplications').Obriy -notlike '*Capabilities') { throw 'Браузер не зареєстровано в Windows' }
  if (Get-Process Obriy -ErrorAction SilentlyContinue) { throw 'Тихе встановлення не мало запускати браузер' }

  $env:OBRIY_UPDATE_FEED = 'http://127.0.0.1:8900/latest.json'
  $page = Join-Path $app 'pages/app.js'
  Set-Content $page 'зіпсовано'
  $browser = Start-Process "$app/Obriy.exe" -ArgumentList '--data-dir', "`"$data`"" -PassThru
  Wait-Until 'завантаження оновлення' { Test-Path "$data/updates/Obriy-99.0.0-setup.exe" }
  Wait-Until 'вікно браузера' { $browser.Refresh(); $browser.MainWindowHandle -ne 0 }
  Start-Sleep 1
  [void]$browser.CloseMainWindow()
  Wait-Until 'закриття браузера' { $browser.HasExited } 20
  Wait-Until 'встановлення оновлення' { (Get-Content $page -Raw -ErrorAction SilentlyContinue) -match 'webview' }
  Wait-Until 'завершення інсталятора' { -not (Get-Process | Where-Object Name -like 'Obriy-99*') }
  if (Get-Process Obriy -ErrorAction SilentlyContinue) { throw 'Після звичайного закриття браузер не мав запускатися знову' }

  $again = Start-Process $file -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/DIR=`"$app`"", '/RELAUNCH=1', "/PROFILE=`"$data`"" -PassThru
  $null = $again.Handle # без цього код завершення буде недоступний
  # Не -Wait: він чекав би й на браузер, який інсталятор запускає
  if (-not $again.WaitForExit(60000)) { throw 'Інсталятор не завершився за хвилину' }
  if ($again.ExitCode) { throw "Інсталятор завершився з кодом $($again.ExitCode)" }
  Wait-Until 'перезапуск після оновлення' { (Get-CimInstance Win32_Process -Filter "Name='Obriy.exe'").CommandLine -like "*--restore*$data*" } 20
}
finally {
  Get-Process Obriy -ErrorAction SilentlyContinue | Stop-Process -Force
  $server | Stop-Process -Force
}

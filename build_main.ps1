param(
  [Parameter(Mandatory = $false)]
  [string]$Version,

  [Parameter(Mandatory = $false)]
  [switch]$UsePaho,

  # Root directory that contains include\MQTTClient.h and lib\paho-mqtt3c.*
  [Parameter(Mandatory = $false)]
  [string]$PahoRoot,

  # Library name without -l prefix, e.g. paho-mqtt3c or paho-mqtt3cs
  [Parameter(Mandatory = $false)]
  [string]$PahoLib = 'paho-mqtt3cs',

  # How to link Paho library:
  # - auto: prefer static if available (e.g. libpaho-mqtt3c-static.a), otherwise dynamic
  # - dynamic: link against DLL import lib (needs libpaho-mqtt3c.dll at runtime)
  # - static: link against static archive (RC-main.exe becomes single-file w.r.t Paho)
  [Parameter(Mandatory = $false)]
  [ValidateSet('auto','dynamic','static')]
  [string]$PahoLink = 'auto'
)

$ErrorActionPreference = 'Stop'

try {
  [Console]::InputEncoding = New-Object System.Text.UTF8Encoding($false)
  [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
} catch {}
$OutputEncoding = [Console]::OutputEncoding

function Invoke-Exe {
  param(
    [Parameter(Mandatory = $true)][string]$FilePath,
    [Parameter(Mandatory = $false)][string[]]$Arguments = @()
  )

  Write-Host ("`n> {0} {1}" -f $FilePath, ($Arguments -join ' '))
  & $FilePath @Arguments
  if ($LASTEXITCODE -ne $null -and $LASTEXITCODE -ne 0) {
    throw "错误：命令执行失败（退出码 ${LASTEXITCODE}）：$FilePath"
  }
}

function Stop-ProcessBestEffort {
  param(
    [Parameter(Mandatory = $true)][string]$ProcessName
  )

  try { & taskkill /im "$ProcessName" /f *> $null } catch {}
  try {
    Get-Process -Name ([System.IO.Path]::GetFileNameWithoutExtension($ProcessName)) -ErrorAction SilentlyContinue |
      Stop-Process -Force -ErrorAction SilentlyContinue
  } catch {}
}

function Remove-FileWithRetry {
  param(
    [Parameter(Mandatory = $true)][string]$Path,
    [int]$Retries = 10,
    [int]$DelayMs = 300
  )

  for ($i = 0; $i -lt $Retries; $i++) {
    try {
      if (Test-Path -LiteralPath $Path) {
        Remove-Item -LiteralPath $Path -Force -ErrorAction Stop
      }
      return
    } catch {
      Start-Sleep -Milliseconds $DelayMs
    }
  }

  if (Test-Path -LiteralPath $Path) {
    throw "错误：无法删除/覆盖 $Path，文件可能正在运行或被占用。请先关闭 RC-main 后重试。"
  }
}

$root = $PSScriptRoot
Set-Location -LiteralPath $root

Write-Host '===== 构建 远程控制 主程序（C/Win32） ====='

# 自动检测并配置 C 编译工具链路径
if (-not (Get-Command gcc -ErrorAction SilentlyContinue)) {
    $CommonGccPaths = @(
        "C:\msys64\mingw64\bin\gcc.exe",
        "C:\msys64\ucrt64\bin\gcc.exe",
        "C:\msys64\mingw32\bin\gcc.exe"
    )
    foreach ($path in $CommonGccPaths) {
        if (Test-Path $path) {
            $GccDir = Split-Path $path
            if ($env:PATH -notlike "*$GccDir*") {
                $env:PATH = "$GccDir;" + $env:PATH
                Write-Host "已自动发现并配置 GCC 路径: $GccDir" -ForegroundColor Gray
            }
            break
        }
    }
}

# 检查基础工具是否存在
foreach ($tool in @('gcc', 'windres')) {
    if (-not (Get-Command $tool -ErrorAction SilentlyContinue)) {
        throw "错误：未能在 PATH 中找到 '$tool'。请先运行 .\setup_C_dev.ps1 部署开发环境，或手动将 MinGW/MSYS2 的 bin 目录加入 PATH。"
    }
}

# 强制仅使用 Paho MQTT C。
# - 不再支持不带 Paho 的构建（rc_mqtt.c 会在编译期要求 RC_USE_PAHO_MQTT）。
if ($PSBoundParameters.ContainsKey('UsePaho') -and -not $UsePaho) {
  throw '错误：当前项目已强制使用 Paho MQTT C，不支持禁用（UsePaho=false）。请安装/配置 Paho，并设置 -PahoRoot 或环境变量 PAHO_MQTT_C_ROOT。'
}
$UsePaho = $true

if (-not $PSBoundParameters.ContainsKey('Version') -or [string]::IsNullOrWhiteSpace($Version)) {
  $Version = Read-Host '请输入版本号（例如 V1.2.3）'
}
if ([string]::IsNullOrWhiteSpace($Version)) {
  throw '错误: 未提供版本号'
}
Write-Host ("使用版本: {0}" -f $Version)

New-Item -ItemType Directory -Force -Path (Join-Path $root 'bin') | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $root 'logs') | Out-Null

Write-Host '尝试结束旧进程（尽力而为）...'
Stop-ProcessBestEffort -ProcessName 'RC-main.exe'
Start-Sleep -Seconds 1

Remove-Item -LiteralPath (Join-Path $root 'src\main\main.o') -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath (Join-Path $root 'src\main\rc_log.o') -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath (Join-Path $root 'src\main\rc_utf.o') -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath (Join-Path $root 'src\main\rc_actions.o') -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath (Join-Path $root 'src\main\rc_router.o') -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath (Join-Path $root 'src\main\rc_mqtt.o') -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath (Join-Path $root 'src\main\rc_main_tray.o') -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath (Join-Path $root 'src\main\rc_config_watcher.o') -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath (Join-Path $root 'src\rc_json_main.o') -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath (Join-Path $root 'src\toml_main.o') -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath (Join-Path $root 'src\rc_notify_main.o') -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath (Join-Path $root 'src\main\main_res.o') -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath (Join-Path $root 'bin\RC-main.exe') -Force -ErrorAction SilentlyContinue
Remove-FileWithRetry -Path (Join-Path $root 'bin\RC-main.exe')

$flags = @(
  '-Wall','-O2',
  '-DUNICODE','-D_UNICODE',
  '-finput-charset=UTF-8',
  '-fexec-charset=UTF-8',
  # 版本宏作为 token 传入（例如 V3.0.0），在 C 侧通过 stringize 转为字符串，避免 PowerShell/Windows 引号转义问题。
  ('-DRC_MAIN_VERSION={0}' -f $Version)
)

# Resolve Paho root from env var if not provided.
if ([string]::IsNullOrWhiteSpace($PahoRoot)) {
  if (-not [string]::IsNullOrWhiteSpace($env:PAHO_MQTT_C_ROOT)) {
    $PahoRoot = $env:PAHO_MQTT_C_ROOT
  }
}

# Auto-detect common MSYS2 prefixes when PAHO_MQTT_C_ROOT is not set.
# This makes fresh environments (including CI) more likely to build without extra flags.
if ([string]::IsNullOrWhiteSpace($PahoRoot)) {
  $msysCandidates = @(
    'C:\msys64\mingw64',
    'C:\msys64\ucrt64'
  )
  foreach ($c in $msysCandidates) {
    $inc = Join-Path $c 'include'
    $lib = Join-Path $c 'lib'
    if ((Test-Path -LiteralPath (Join-Path $inc 'MQTTClient.h')) -and (Test-Path -LiteralPath $lib)) {
      $PahoRoot = $c
      break
    }
  }
}

# 默认使用静态链接 Paho（消除 libpaho-mqtt3cs.dll/libcrypto/libssl 运行时依赖）
if ($PahoLink -eq 'auto') { $PahoLink = 'static' }

$linkExtra = @()
$PahoLinkModeResolved = 'none'
if ($UsePaho) {
  if ([string]::IsNullOrWhiteSpace($PahoRoot)) {
    throw '错误：指定了 -UsePaho，但 -PahoRoot（或环境变量 PAHO_MQTT_C_ROOT）为空'
  }
  $pahoInclude = Join-Path $PahoRoot 'include'
  $pahoLibDir = Join-Path $PahoRoot 'lib'
  if (-not (Test-Path -LiteralPath $pahoInclude)) {
    throw "错误：未找到 Paho include 目录：$pahoInclude"
  }
  if (-not (Test-Path -LiteralPath $pahoLibDir)) {
    throw "错误：未找到 Paho lib 目录：$pahoLibDir"
  }

  # Decide whether to link Paho statically.
  $wantStatic = $false
  if ($PahoLink -eq 'static') { $wantStatic = $true }
  elseif ($PahoLink -eq 'dynamic') { $wantStatic = $false }
  else {
    # auto
    $wantStatic = $true
  }

  $pahoChosenLib = $PahoLib
  $pahoLinkMode = 'dynamic'

  if ($wantStatic) {
    $candidateLibs = @()
    if ($PahoLib -match '-static$') {
      $candidateLibs += $PahoLib
    } else {
      $candidateLibs += ($PahoLib + '-static')
      $candidateLibs += $PahoLib
    }

    foreach ($libName in $candidateLibs) {
      $archive = Join-Path $pahoLibDir ("lib{0}.a" -f $libName)
      if (Test-Path -LiteralPath $archive) {
        $pahoChosenLib = $libName
        $pahoLinkMode = 'static'
        break
      }
    }

    if ($pahoLinkMode -ne 'static' -and $PahoLink -eq 'static') {
      throw "错误：指定了 -PahoLink static，但未找到静态库。请确认存在类似 lib$PahoLib-static.a（或 lib$PahoLib.a）的文件于：$pahoLibDir"
    }
  }

  $PahoLinkModeResolved = $pahoLinkMode
  Write-Host ("使用 Paho MQTT C：root={0} lib={1} link={2}" -f $PahoRoot, $pahoChosenLib, $pahoLinkMode)
  $flags += '-DRC_USE_PAHO_MQTT'
  $flags += ("-I{0}" -f $pahoInclude)
  $linkExtra += ("-L{0}" -f $pahoLibDir)

  if ($pahoLinkMode -eq 'static') {
    $linkExtra += '-Wl,-Bstatic'
    $linkExtra += ("-l{0}" -f $pahoChosenLib)
    $linkExtra += '-Wl,-Bdynamic'
  } else {
    $linkExtra += ("-l{0}" -f $pahoChosenLib)
  }
}

Write-Host '编译源码...'
Write-Host '编译资源文件...'
Invoke-Exe -FilePath 'windres' -Arguments @(
  '-c', '65001',
  'src\main\main.rc',
  '-o', 'src\main\main_res.o'
)

Invoke-Exe -FilePath 'gcc' -Arguments ($flags + @('-c','src\rc_json.c','-o','src\rc_json_main.o'))
Invoke-Exe -FilePath 'gcc' -Arguments ($flags + @('-c','src\toml.c','-o','src\toml_main.o'))
Invoke-Exe -FilePath 'gcc' -Arguments ($flags + @('-c','src\rc_notify.c','-o','src\rc_notify_main.o'))
Invoke-Exe -FilePath 'gcc' -Arguments ($flags + @('-c','src\main\rc_log.c','-o','src\main\rc_log.o'))
Invoke-Exe -FilePath 'gcc' -Arguments ($flags + @('-c','src\main\rc_utf.c','-o','src\main\rc_utf.o'))
Invoke-Exe -FilePath 'gcc' -Arguments ($flags + @('-c','src\main\rc_actions.c','-o','src\main\rc_actions.o'))
Invoke-Exe -FilePath 'gcc' -Arguments ($flags + @('-c','src\main\rc_router.c','-o','src\main\rc_router.o'))
Invoke-Exe -FilePath 'gcc' -Arguments ($flags + @('-c','src\main\rc_config_watcher.c','-o','src\main\rc_config_watcher.o'))
Invoke-Exe -FilePath 'gcc' -Arguments ($flags + @('-c','src\main\rc_mqtt.c','-o','src\main\rc_mqtt.o'))
Invoke-Exe -FilePath 'gcc' -Arguments ($flags + @('-c','src\main\rc_main_tray.c','-o','src\main\rc_main_tray.o'))
Invoke-Exe -FilePath 'gcc' -Arguments ($flags + @('-c','src\main\main.c','-o','src\main\main.o'))

Write-Host '链接...'

$linkArgs = @(
  'src\main\main.o',
  'src\main\rc_log.o',
  'src\main\rc_utf.o',
  'src\main\rc_actions.o',
  'src\main\rc_router.o',
  'src\main\rc_config_watcher.o',
  'src\main\rc_mqtt.o',
  'src\main\rc_main_tray.o',
  'src\main\main_res.o',
  'src\rc_json_main.o',
  'src\toml_main.o',
  'src\rc_notify_main.o',
  '-o','bin\RC-main.exe',
  '-mwindows',
  '-municode',
  '-lshlwapi','-lshell32','-luser32',
  '-lole32','-loleaut32','-luuid','-lwbemuuid',
  '-ldxva2'
  # 注意：Paho 静态库依赖 ws2_32/crypt32/rpcrt4/advapi32，
  # 对于静态库链接，依赖库需要放到静态库之后，避免 undefined reference。
  # 因此这里暂不放 ws2_32，稍后根据模式追加。
)

if ($linkExtra -and $linkExtra.Count -gt 0) {
  $linkArgs += $linkExtra
}

# Append libraries that are sensitive to link order (especially for static Paho).
if ($PahoLinkModeResolved -eq 'static') {
  # 静态链接 OpenSSL 和 GCC 运行时（消除 libcrypto-3-x64.dll/libssl-3-x64.dll 依赖）
  if ($PahoLib -match 's$') {
    $linkArgs += @('-Wl,-Bstatic')
    $linkArgs += @('-lssl', '-lcrypto')
    $linkArgs += @('-Wl,-Bdynamic')
  }
  # OpenSSL 的 libcrypto 在 UCRT64 构建下需要 BCryptGenRandom（bcrypt），补上 -lbcrypt。
  $linkArgs += @('-lws2_32','-lcrypt32','-lrpcrt4','-ladvapi32','-lbcrypt')
} else {
  $linkArgs += @('-lws2_32')
}

Invoke-Exe -FilePath 'gcc' -Arguments $linkArgs


Write-Host '构建成功: bin\RC-main.exe'

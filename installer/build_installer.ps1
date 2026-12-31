<#
Remote Controls 项目打包脚本 (PowerShell)
用法：
    - 双击运行（推荐）
    - 或在任意目录执行：pwsh -NoProfile -ExecutionPolicy Bypass -File installer/build_installer.ps1 [版本号]
说明：
    - 脚本使用自身路径解析，不依赖当前工作目录。
#>

param(
    [string]$Version = "",
    [switch]$NoPause
)

# 统一编码：避免 PowerShell 5.1 下脚本/外部命令中文输出出现乱码
try {
    [Console]::InputEncoding = [System.Text.UTF8Encoding]::new($false)
    [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
    $OutputEncoding = [Console]::OutputEncoding
} catch {
}

function Pause-IfNeeded {
    param([string]$Message = '按Enter键退出')
    if (-not $NoPause) {
        Read-Host $Message
    }
}

function Write-FullLogIfCi {
    param(
        [Parameter(Mandatory = $true)][string]$Title,
        [Parameter(Mandatory = $true)][string]$LogPath
    )

    $isCi = ($env:GITHUB_ACTIONS -eq 'true') -or ($env:CI -eq 'true')
    # 默认不在脚本内联输出完整日志：GitHub Actions workflow 已在失败时统一输出 logs/*.log，
    # 否则会造成“完整日志重复打印”。如确实需要内联全文，设置 RC_CI_INLINE_LOG=1。
    $inline = ($env:RC_CI_INLINE_LOG -eq '1') -or ($env:RC_CI_INLINE_LOG -eq 'true')
    if (-not $isCi -or -not $inline) { return }
    if (-not (Test-Path -LiteralPath $LogPath)) { return }

    Write-Host "";
    Write-Host ("===== CI FULL LOG: {0} ({1}) =====" -f $Title, (Split-Path -Leaf $LogPath)) -ForegroundColor Cyan
    Get-Content -LiteralPath $LogPath -Raw
    Write-Host ("===== CI FULL LOG END: {0} =====" -f $Title) -ForegroundColor Cyan
}

Write-Host "========================================"
Write-Host "远程控制 项目打包脚本"
Write-Host "========================================"
Write-Host ""

# 显示版本信息
if ($Version) {
    Write-Host "指定版本: $Version" -ForegroundColor Green
} else {
    Write-Host ""
    Write-Host "请输入版本号 (格式: X.Y.Z，如 1.0.0)" -ForegroundColor Yellow
    Write-Host "留空使用当前版本信息" -ForegroundColor Cyan
    $InputVersion = Read-Host "版本号"
    if ($InputVersion.Trim()) {
        $Version = $InputVersion.Trim()
        Write-Host "输入版本: $Version" -ForegroundColor Green
    } else {
        Write-Host "使用当前版本信息" -ForegroundColor Cyan
    }
}

# 计算脚本与项目根路径（与当前目录无关）
$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$InstallerDir = $ScriptDir
$Root = (Resolve-Path (Join-Path $ScriptDir '..')).Path

# 检查项目根目录（C 版主程序/托盘）
$BuildMainPs1 = (Join-Path $Root 'build_main.ps1')
$BuildTrayPs1 = (Join-Path $Root 'build_tray.ps1')
if (-not (Test-Path $BuildMainPs1) -or -not (Test-Path $BuildTrayPs1)) {
    Write-Host "错误：未找到 C 版构建脚本 build_main.ps1/build_tray.ps1" -ForegroundColor Red
    Write-Host "请在项目根目录包含 build_main.ps1 与 build_tray.ps1" -ForegroundColor Yellow
    Pause-IfNeeded
    exit 1
}

# 切换到项目根目录
Set-Location $Root

# 日志目录（集中保存详细日志，主输出尽量中文）
$LogDir = Join-Path $Root 'logs'
New-Item -ItemType Directory -Force -Path $LogDir | Out-Null

function Get-LogSummary {
    param(
        [Parameter(Mandatory = $true)][string]$LogPath
    )
    $summary = [ordered]@{
        Path = $LogPath
        ErrorCount = 0
        WarningCount = 0
        FirstError = $null
        FirstWarning = $null
    }

    if (-not (Test-Path -LiteralPath $LogPath)) {
        return [pscustomobject]$summary
    }

    # 注意：这些关键字匹配主要用于“统计与摘要”，不会修改英文原文日志。
    # 尽量避免宽泛关键字（如“exception”）造成误报，优先匹配工具常见错误标记。
    $errorPatterns = @(
        '(?im)Traceback \(most recent call last\):',
        '(?im)^\s*\d+\s+ERROR:',
        '(?im)^\s*ERROR:',
        '(?im)\bfatal error\b',
        '(?im)(^|\s)error:'
    )
    $warningPatterns = @(
        '(?im)^\s*\d+\s+WARNING:',
        '(?im)^\s*WARNING:',
        '(?im)(^|\s)warning:',
        '(?im)deprecated'
    )

    try {
        foreach ($p in $errorPatterns) {
            $m = Select-String -LiteralPath $LogPath -Pattern $p -AllMatches -ErrorAction SilentlyContinue
            if ($m) {
                $summary.ErrorCount += @($m).Count
                if (-not $summary.FirstError) { $summary.FirstError = @($m)[0].Line }
            }
        }
        foreach ($p in $warningPatterns) {
            $m = Select-String -LiteralPath $LogPath -Pattern $p -AllMatches -ErrorAction SilentlyContinue
            if ($m) {
                $summary.WarningCount += @($m).Count
                if (-not $summary.FirstWarning) { $summary.FirstWarning = @($m)[0].Line }
            }
        }
    } catch {
        # 统计失败不应影响构建
    }

    return [pscustomobject]$summary
}

function Write-ToolLogSummary {
    param(
        [Parameter(Mandatory = $true)][string]$Title,
        [Parameter(Mandatory = $true)][string]$LogPath
    )
    $s = Get-LogSummary -LogPath $LogPath
    $leaf = Split-Path -Leaf $LogPath
    Write-Host ("  摘要（{0}）：错误 {1} 条，警告 {2} 条。详见 logs\\{3}" -f $Title, $s.ErrorCount, $s.WarningCount, $leaf) -ForegroundColor DarkCyan
    if ($s.FirstError) {
        Write-Host ("  首条错误（英文原文摘录）：{0}" -f $s.FirstError) -ForegroundColor DarkYellow
    } elseif ($s.FirstWarning) {
        Write-Host ("  首条警告（英文原文摘录）：{0}" -f $s.FirstWarning) -ForegroundColor DarkYellow
    }
}

# 兼容：优先使用 pwsh（PowerShell 7+），否则回退到当前会话直接调用
$Pwsh = Get-Command pwsh -ErrorAction SilentlyContinue
function Invoke-ChildBuildScript {
    param(
        [Parameter(Mandatory = $true)][string]$ScriptPath,
        [Parameter(Mandatory = $false)][string]$CVersion = ""
    )

    if ($Pwsh) {
        if ($CVersion) { & $Pwsh.Path -NoProfile -ExecutionPolicy Bypass -File $ScriptPath -Version $CVersion }
        else { & $Pwsh.Path -NoProfile -ExecutionPolicy Bypass -File $ScriptPath }
    } else {
        if ($CVersion) { & $ScriptPath -Version $CVersion }
        else { & $ScriptPath }
    }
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
            return $true
        } catch {
            Start-Sleep -Milliseconds $DelayMs
        }
    }

    return (-not (Test-Path -LiteralPath $Path))
}

function Write-TextPreservingBom {
    param([string]$Path, [string]$Text)
    $bytes = [System.IO.File]::ReadAllBytes($Path)
    $hasBom = ($bytes.Length -ge 3) -and ($bytes[0] -eq 0xEF) -and ($bytes[1] -eq 0xBB) -and ($bytes[2] -eq 0xBF)
    $enc = New-Object System.Text.UTF8Encoding($hasBom)
    [System.IO.File]::WriteAllText($Path, $Text, $enc)
}

# 版本同步（纯 PowerShell，不依赖 Python）：
# 生成 version_info.py / version.txt，并同步新版 .NET GUI 的 csproj 与窗口显示版本
function Update-VersionFiles {
    param([Parameter(Mandatory = $true)][string]$NewVersion)

    try {
        $mainVersion = $NewVersion
        if ($NewVersion.Contains('-')) {
            $mainVersion = $NewVersion.Substring(0, $NewVersion.IndexOf('-'))
        }
        $parts = @($mainVersion.Split('.'))
        while ($parts.Count -lt 3) { $parts += '0' }
        $major = [int]$parts[0]
        $minor = [int]$parts[1]
        $patch = [int]$parts[2]
        $build = 0
        if ($parts.Count -gt 3) { $build = [int]$parts[3] }
    } catch {
        Write-Host "错误：版本号格式不正确: $NewVersion（正确格式: X.Y.Z 或 X.Y.Z.B）" -ForegroundColor Red
        return $false
    }

    try {
        $numericVersion = "$major.$minor.$patch.$build"
        $year = (Get-Date).Year
        $stamp = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss')

        $versionInfoTemplate = @'
#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
版本信息配置文件
所有程序的版本信息统一在此管理
自动生成于: __STAMP__
"""

# 主版本信息
VERSION = "__VERSION__"
VERSION_MAJOR = __MAJOR__
VERSION_MINOR = __MINOR__
VERSION_PATCH = __PATCH__
VERSION_BUILD = __BUILD__

# 应用信息
APP_NAME = "Remote Controls"
APP_NAME_CN = "远程控制"
COMPANY = "SpacJoy"
COPYRIGHT = f"Copyright © 2024-__YEAR__ {COMPANY}"
DESCRIPTION = "Windows 远程控制工具套件"

# GitHub 信息
GITHUB_REPO = "SpacJoy/Remote-Controls"
GITHUB_URL = f"https://github.com/{GITHUB_REPO}"
RELEASE_URL = f"{GITHUB_URL}/releases"

# 程序文件信息
PROGRAMS = {
    "main": {
        "name": "RC-main",
        "display_name": "远程控制主程序",
        "description": "Remote Controls Main Program",
        "exe_name": "RC-main.exe"
    },
    "gui": {
        "name": "RC-GUI", 
        "display_name": "远程控制配置界面",
        "description": "Remote Controls Configuration GUI",
        "exe_name": "RC-GUI.exe"
    },
    "tray": {
        "name": "RC-tray",
        "display_name": "远程控制托盘",
        "description": "Remote Controls System Tray",
        "exe_name": "RC-tray.exe"
    }
}

def get_version_string():
    """获取版本字符串"""
    return VERSION

def get_version_tuple():
    """获取版本元组"""
    return (VERSION_MAJOR, VERSION_MINOR, VERSION_PATCH, VERSION_BUILD)

def get_version_info():
    """获取完整版本信息"""
    return {
        "version": VERSION,
        "version_tuple": get_version_tuple(),
        "app_name": APP_NAME,
        "app_name_cn": APP_NAME_CN,
        "company": COMPANY,
        "copyright": COPYRIGHT,
        "description": DESCRIPTION,
        "github_url": GITHUB_URL,
        "release_url": RELEASE_URL
    }

def get_program_info(program_key):
    """获取指定程序的信息"""
    if program_key in PROGRAMS:
        info = PROGRAMS[program_key].copy()
        info.update(get_version_info())
        return info
    return None

if __name__ == "__main__":
    print(f"Remote Controls v{VERSION}")
    print(f"版本信息: {get_version_info()}")
'@
        $versionInfo = $versionInfoTemplate.Replace('__STAMP__', $stamp).Replace('__VERSION__', $NewVersion).Replace('__MAJOR__', [string]$major).Replace('__MINOR__', [string]$minor).Replace('__PATCH__', [string]$patch).Replace('__BUILD__', [string]$build).Replace('__YEAR__', [string]$year)

        $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
        $pyOutDir = Join-Path $Root 'src\python'
        if (-not (Test-Path -LiteralPath $pyOutDir)) { New-Item -ItemType Directory -Force -Path $pyOutDir | Out-Null }
        [System.IO.File]::WriteAllText((Join-Path $pyOutDir 'version_info.py'), $versionInfo, $utf8NoBom)
        [System.IO.File]::WriteAllText((Join-Path $Root 'version.txt'), "VERSION=$NewVersion`n", $utf8NoBom)

        # 同步新版 .NET GUI 的 csproj 与窗口显示版本
        $csprojPath = Join-Path $Root 'src\dotnet\RC-GUI\RC-GUI.csproj'
        if (Test-Path -LiteralPath $csprojPath) {
            $cs = [System.IO.File]::ReadAllText($csprojPath)
            $cs = [regex]::Replace($cs, '<Version>[^<]*</Version>', "<Version>$NewVersion</Version>")
            $cs = [regex]::Replace($cs, '<AssemblyVersion>[^<]*</AssemblyVersion>', "<AssemblyVersion>$numericVersion</AssemblyVersion>")
            $cs = [regex]::Replace($cs, '<FileVersion>[^<]*</FileVersion>', "<FileVersion>$numericVersion</FileVersion>")
            Write-TextPreservingBom -Path $csprojPath -Text $cs
        }

        $mainCsPath = Join-Path $Root 'src\dotnet\RC-GUI\MainWindow.xaml.cs'
        if (Test-Path -LiteralPath $mainCsPath) {
            $mc = [System.IO.File]::ReadAllText($mainCsPath)
            $mc = [regex]::Replace($mc, '(public const string AppVersion = ")[^"]*(";)', { param($m) $m.Groups[1].Value + $NewVersion + $m.Groups[2].Value })
            Write-TextPreservingBom -Path $mainCsPath -Text $mc
        }

        # 旧版 Python GUI 源码保留，仅同步其硬编码版本（若仍存在）
        $legacyGui = Join-Path $Root 'src\python\GUI.py'
        if (Test-Path -LiteralPath $legacyGui) {
            $lg = [System.IO.File]::ReadAllText($legacyGui)
            $newLg = [regex]::Replace($lg, 'BANBEN\s*=\s*"V[\d\.\w-]+"', { param($m) 'BANBEN = "V' + $NewVersion + '"' })
            if ($newLg -ne $lg) { Write-TextPreservingBom -Path $legacyGui -Text $newLg }
        }

        return $true
    } catch {
        Write-Host "错误：写入版本文件失败: $($_.Exception.Message)" -ForegroundColor Red
        return $false
    }
}

# 更新版本信息（直接用 PowerShell 同步版本文件，不再依赖 Python）
Write-Host ""
Write-Host "[1/6] 更新版本信息..." -ForegroundColor Yellow
if ($Version) {
    if (-not (Update-VersionFiles -NewVersion $Version)) {
        Write-Host "错误：版本信息更新失败" -ForegroundColor Red
        Pause-IfNeeded
        exit 1
    }
    Write-Host "版本已更新为: $Version" -ForegroundColor Green
} else {
    Write-Host "保持当前版本信息" -ForegroundColor Cyan
}

# 清理旧的构建文件
Write-Host ""
Write-Host "[2/6] 清理旧的构建文件..." -ForegroundColor Yellow
if (Test-Path (Join-Path $InstallerDir 'dist')) { Remove-Item -Path (Join-Path $InstallerDir 'dist') -Recurse -Force }
if (Test-Path (Join-Path $InstallerDir 'build')) { Remove-Item -Path (Join-Path $InstallerDir 'build') -Recurse -Force }
Write-Host "完成清理" -ForegroundColor Green

# 为 dist 准备目录
$DistDir = (Join-Path $InstallerDir 'dist')
New-Item -ItemType Directory -Force -Path $DistDir | Out-Null

# 注意：不再把 res\top.ico 安装到 {app} 目录。
# 安装器本身的图标仍由 Remote-Controls.iss 的 SetupIconFile=..\res\top.ico 提供。

# 构建 C 版主程序（RC-main.exe）
Write-Host ""
Write-Host "[3/6] 构建 C 版主程序 RC-main.exe..." -ForegroundColor Yellow

# 统一给 C 构建脚本传入形如 V1.2.3 的版本字符串
$CVersion = ""
if ($Version) { $CVersion = $Version } else { $CVersion = "" }
if (-not $CVersion) {
    # 与后续 FinalVersion 一致：如果用户未指定版本，则稍后会从 version_info 解析；
    # 这里先占位，让 build_main/build_tray 自己提示。
    $CVersion = ""
}
if ($CVersion -and -not $CVersion.StartsWith('V')) { $CVersion = "V$CVersion" }

$MainBuildLog = Join-Path $LogDir 'build_main.log'
Write-Host "  详细日志：logs\build_main.log" -ForegroundColor Cyan
if ($CVersion) {
    Invoke-ChildBuildScript -ScriptPath $BuildMainPs1 -CVersion $CVersion *>&1 | Out-File -FilePath $MainBuildLog -Encoding utf8
} else {
    Invoke-ChildBuildScript -ScriptPath $BuildMainPs1 *>&1 | Out-File -FilePath $MainBuildLog -Encoding utf8
}
if ($LASTEXITCODE -ne 0) {
    Write-Host "错误：C 版主程序构建失败" -ForegroundColor Red
    Write-FullLogIfCi -Title 'C 主程序构建' -LogPath $MainBuildLog
    Pause-IfNeeded
    exit 1
}
Write-ToolLogSummary -Title 'C 主程序构建' -LogPath $MainBuildLog

$BuiltMainExe = (Join-Path $Root 'bin\RC-main.exe')
if (-not (Test-Path $BuiltMainExe)) {
    Write-Host "错误：未找到构建产物 $BuiltMainExe" -ForegroundColor Red
    Pause-IfNeeded
    exit 1
}
Copy-Item -LiteralPath $BuiltMainExe -Destination (Join-Path $DistDir 'RC-main.exe') -Force

# ---- 打包 C 主程序的运行时依赖 DLL（例如 Paho MQTT C）----
function Copy-RuntimeDllIfImported {
    param(
        [Parameter(Mandatory = $true)][string]$ExePath,
        [Parameter(Mandatory = $true)][string]$DllName,
        [Parameter(Mandatory = $true)][string]$DestDir
    )

    try {
        $objdumpCmd = Get-Command objdump -ErrorAction SilentlyContinue
        $need = $true
        if ($objdumpCmd) {
            $imports = & $objdumpCmd.Path -p $ExePath 2>$null |
                Select-String -Pattern 'DLL Name:' -ErrorAction SilentlyContinue |
                Select-Object -ExpandProperty Line

            $need = $false
            foreach ($line in @($imports)) {
                if ($line -match ([regex]::Escape($DllName))) { $need = $true; break }
            }
        }
        if (-not $need) { return }

        $candidates = @()
        if ($env:PAHO_MQTT_C_ROOT) {
            $candidates += (Join-Path $env:PAHO_MQTT_C_ROOT (Join-Path 'bin' $DllName))
        }
        if ($objdumpCmd) {
            $candidates += (Join-Path (Split-Path -Parent $objdumpCmd.Path) $DllName)
        }
        $candidates += (Join-Path 'C:\msys64\mingw64\bin' $DllName)
        $candidates += (Join-Path 'C:\msys64\ucrt64\bin' $DllName)

        $found = $null
        foreach ($p in $candidates) {
            if ($p -and (Test-Path -LiteralPath $p)) { $found = $p; break }
        }

        if (-not $found) {
            Write-Host ("  警告：检测到依赖 DLL '{0}'，但未找到可复制文件。请确认已安装/可访问 Paho MQTT C (MSYS2) 或设置 PAHO_MQTT_C_ROOT。" -f $DllName) -ForegroundColor Yellow
            return
        }

        Copy-Item -LiteralPath $found -Destination (Join-Path $DestDir $DllName) -Force
        Write-Host ("  已打包依赖 DLL：{0}" -f $DllName) -ForegroundColor Green
    } catch {
        Write-Host ("  警告：尝试打包依赖 DLL '{0}' 失败：{1}" -f $DllName, $_.Exception.Message) -ForegroundColor Yellow
    }
}

Copy-RuntimeDllIfImported -ExePath $BuiltMainExe -DllName 'libpaho-mqtt3cs.dll' -DestDir $DistDir
Copy-RuntimeDllIfImported -ExePath $BuiltMainExe -DllName 'libpaho-mqtt3c.dll' -DestDir $DistDir

# 构建新版 .NET GUI（主用 GUI；同时发布带运行时与不带运行时两个版本；旧版 Python GUI 仅保留源码，不再打包）
Write-Host ""
Write-Host "[4/6] 构建新版 GUI 程序（带运行时 RC-GUI.exe / 不带运行时 RC-GUI-NoRuntime.exe）..." -ForegroundColor Yellow
$DotNetCmd = Get-Command dotnet -ErrorAction SilentlyContinue
if (-not $DotNetCmd) {
    Write-Host "错误：未找到 dotnet，请安装 .NET 10 SDK 后再构建" -ForegroundColor Red
    Pause-IfNeeded
    exit 1
}

$GuiProject = Join-Path $Root 'src\dotnet\RC-GUI\RC-GUI.csproj'
if (-not (Test-Path -LiteralPath $GuiProject)) {
    Write-Host "错误：未找到新版 GUI 项目 $GuiProject" -ForegroundColor Red
    Pause-IfNeeded
    exit 1
}

# ① 带运行时版：自包含单文件发布（win-x64），产物名由 csproj 的 AssemblyName 决定（RC-GUI.exe）
$DotNetLog = Join-Path $LogDir 'dotnet_publish.log'
Write-Host "  详细日志（带运行时）：logs\dotnet_publish.log" -ForegroundColor Cyan
& $DotNetCmd.Source publish $GuiProject `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -o $DistDir *>&1 | Out-File -FilePath $DotNetLog -Encoding utf8
if ($LASTEXITCODE -ne 0) {
    Write-Host "错误：新版 GUI（带运行时）构建失败" -ForegroundColor Red
    Write-FullLogIfCi -Title '.NET GUI 发布（带运行时）' -LogPath $DotNetLog
    Pause-IfNeeded
    exit 1
}
Write-Host "  GUI（带运行时）构建完成" -ForegroundColor Green
Write-ToolLogSummary -Title '.NET GUI 发布（带运行时）' -LogPath $DotNetLog

$BuiltGuiExe = (Join-Path $DistDir 'RC-GUI.exe')
if (-not (Test-Path -LiteralPath $BuiltGuiExe)) {
    Write-Host "错误：未找到构建产物 $BuiltGuiExe" -ForegroundColor Red
    Pause-IfNeeded
    exit 1
}
if (-not (Test-Path -LiteralPath (Join-Path $DistDir 'res\languages\en-US.json'))) {
    Write-Host "错误：未找到新版 GUI 语言资源 res\languages\en-US.json" -ForegroundColor Red
    Pause-IfNeeded
    exit 1
}

# ② 不带运行时版：框架依赖单文件发布（需要用户自行安装 .NET 10 Desktop Runtime）
$NoRuntimeBuildDir = Join-Path $InstallerDir 'build\gui-noruntime'
if (Test-Path -LiteralPath $NoRuntimeBuildDir) { Remove-Item -LiteralPath $NoRuntimeBuildDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $NoRuntimeBuildDir | Out-Null
$DotNetLogNoRuntime = Join-Path $LogDir 'dotnet_publish_noruntime.log'
Write-Host "  详细日志（不带运行时）：logs\dotnet_publish_noruntime.log" -ForegroundColor Cyan
& $DotNetCmd.Source publish $GuiProject `
    -c Release `
    -r win-x64 `
    --self-contained false `
    -p:PublishSingleFile=true `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -o $NoRuntimeBuildDir *>&1 | Out-File -FilePath $DotNetLogNoRuntime -Encoding utf8
if ($LASTEXITCODE -ne 0) {
    Write-Host "错误：新版 GUI（不带运行时）构建失败" -ForegroundColor Red
    Write-FullLogIfCi -Title '.NET GUI 发布（不带运行时）' -LogPath $DotNetLogNoRuntime
    Pause-IfNeeded
    exit 1
}
Write-Host "  GUI（不带运行时）构建完成" -ForegroundColor Green
Write-ToolLogSummary -Title '.NET GUI 发布（不带运行时）' -LogPath $DotNetLogNoRuntime

$BuiltGuiNoRuntimeSrc = Join-Path $NoRuntimeBuildDir 'RC-GUI.exe'
if (-not (Test-Path -LiteralPath $BuiltGuiNoRuntimeSrc)) {
    Write-Host "错误：未找到构建产物 $BuiltGuiNoRuntimeSrc" -ForegroundColor Red
    Pause-IfNeeded
    exit 1
}
$BuiltGuiNoRuntimeExe = Join-Path $DistDir 'RC-GUI-NoRuntime.exe'
Copy-Item -LiteralPath $BuiltGuiNoRuntimeSrc -Destination $BuiltGuiNoRuntimeExe -Force

# 构建 C 版托盘（RC-tray.exe）
Write-Host ""
Write-Host "[5/6] 构建 C 版托盘程序 RC-tray.exe..." -ForegroundColor Yellow
$TrayBuildLog = Join-Path $LogDir 'build_tray.log'
Write-Host "  详细日志：logs\build_tray.log" -ForegroundColor Cyan
if ($CVersion) {
    Invoke-ChildBuildScript -ScriptPath $BuildTrayPs1 -CVersion $CVersion *>&1 | Out-File -FilePath $TrayBuildLog -Encoding utf8
} else {
    Invoke-ChildBuildScript -ScriptPath $BuildTrayPs1 *>&1 | Out-File -FilePath $TrayBuildLog -Encoding utf8
}
if ($LASTEXITCODE -ne 0) {
    Write-Host "错误：C 版托盘程序构建失败" -ForegroundColor Red
    Write-FullLogIfCi -Title 'C 托盘构建' -LogPath $TrayBuildLog
    Pause-IfNeeded
    exit 1
}
Write-ToolLogSummary -Title 'C 托盘构建' -LogPath $TrayBuildLog

$BuiltTrayExe = (Join-Path $Root 'bin\RC-tray.exe')
if (-not (Test-Path $BuiltTrayExe)) {
    Write-Host "错误：未找到构建产物 $BuiltTrayExe" -ForegroundColor Red
    Pause-IfNeeded
    exit 1
}
Copy-Item -LiteralPath $BuiltTrayExe -Destination (Join-Path $DistDir 'RC-tray.exe') -Force

# 检查Inno Setup是否安装
Write-Host ""
Write-Host "[6/6] 生成安装包..." -ForegroundColor Yellow

# 确定最终使用的版本号
$FinalVersion = ""
if ($Version) {
    $FinalVersion = $Version
    Write-Host "  使用指定版本：$FinalVersion" -ForegroundColor Cyan
} else {
    # 如果没有指定版本，尝试从 src/python/version_info.py 读取
    $VersionInfoFile = (Join-Path $Root 'src\python\version_info.py')
    if (Test-Path $VersionInfoFile) {
        $VersionInfoContent = Get-Content -Path $VersionInfoFile -Raw

        # 使用 here-string 定义正则，避免在 PowerShell 5.1 中嵌套引号导致解析错误
        $regex = @'
VERSION\s*=\s*(['"])([^'"']+)\1
'@

        if ($VersionInfoContent -match $regex) {
            # 正则中第2个捕获组为实际版本号
            $FinalVersion = $matches[2]
            Write-Host "  从 src/python/version_info.py 检测到版本：$FinalVersion" -ForegroundColor Cyan
        } else {
            $FinalVersion = "0.0.0"
            Write-Host "  警告：无法从 src/python/version_info.py 解析版本号，使用默认版本：$FinalVersion" -ForegroundColor Yellow
        }
    } else {
        $FinalVersion = "0.0.0"
        Write-Host "  警告：未找到 src/python/version_info.py，使用默认版本：$FinalVersion" -ForegroundColor Yellow
    }
}

# 创建临时版本文件供 Inno Setup 读取
$VersionTmpFile = (Join-Path $InstallerDir 'version.tmp')
Set-Content -Path $VersionTmpFile -Value $FinalVersion -Encoding ASCII -NoNewline
Write-Host "  版本信息已写入临时文件：$FinalVersion" -ForegroundColor Green

# 检查 Inno Setup 是否安装，支持多种默认安装路径
$InnoPath = ""
$IsccInPath = Get-Command iscc -ErrorAction SilentlyContinue
if ($IsccInPath) {
    $InnoPath = $IsccInPath.Source
    Write-Host "  在 PATH 中找到 Inno Setup: $InnoPath" -ForegroundColor Gray
} else {
    $PossibleInnoPaths = @(
        "C:\Program Files (x86)\Inno Setup 6\iscc.exe",
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\iscc.exe"
    )

    foreach ($p in $PossibleInnoPaths) {
        if (Test-Path $p) {
            $InnoPath = $p
            Write-Host "  在默认路径找到 Inno Setup: $InnoPath" -ForegroundColor Gray
            break
        }
    }
}

if (-not $InnoPath) {
    Write-Host "错误：未找到 Inno Setup 6，请确保已安装到以下路径之一：" -ForegroundColor Red
    $PossibleInnoPaths | ForEach-Object { Write-Host "  - $_" -ForegroundColor Yellow }
    Write-Host "或将其添加到系统 PATH 中。" -ForegroundColor Yellow
    Pause-IfNeeded
    exit 1
}

# 生成安装包（两套：默认带运行时版；-NoRuntime 不带运行时版）
$IssPath = (Join-Path $InstallerDir 'Remote-Controls.iss')
# 必须显式以 UTF-8 读取：PS 5.1 下 Get-Content -Raw 默认按系统 ANSI(GBK) 解码无 BOM 的 UTF-8 文件，
# 会把中文破坏成乱码，甚至吞掉相邻的引号字节(0x22)，导致 Inno Setup 报 "Mismatched or misplaced quotes"。
$IssContent = Get-Content -Path $IssPath -Raw -Encoding UTF8
$IssEncoding = if ($PSVersionTable.PSVersion.Major -ge 6) { 'utf8BOM' } else { 'utf8' }

$InstallerVariants = @(
    @{
        Name      = '带运行时版'
        GuiSource = 'dist\RC-GUI.exe'
        Suffix    = ''
        TempIss   = (Join-Path $InstallerDir 'Remote-Controls-temp.iss')
        LogName   = 'inno_setup.log'
    },
    @{
        Name      = '不带运行时版'
        GuiSource = 'dist\RC-GUI-NoRuntime.exe'
        Suffix    = '-NoRuntime'
        TempIss   = (Join-Path $InstallerDir 'Remote-Controls-temp-noruntime.iss')
        LogName   = 'inno_setup_noruntime.log'
    }
)

foreach ($variant in $InstallerVariants) {
    Write-Host ("  生成安装包（{0}）..." -f $variant.Name) -ForegroundColor Cyan
    $IssPrefix = "#define MyAppVersion `"$FinalVersion`"`r`n" +
                 "#define GuiSource `"$($variant.GuiSource)`"`r`n" +
                 "#define InstallerSuffix `"$($variant.Suffix)`"`r`n"
    Set-Content -Path $variant.TempIss -Value ($IssPrefix + $IssContent) -Encoding $IssEncoding

    # 若上一次生成的安装包仍被占用（例如被打开/正在运行），iscc.exe 会以 Error 32 失败。
    # 这里提前尝试删除目标输出文件，失败则给出明确提示。
    $ExpectedInstallerExe = Join-Path $InstallerDir ("dist\installer\Remote-Controls-Installer-{0}{1}.exe" -f $FinalVersion, $variant.Suffix)
    if (Test-Path -LiteralPath $ExpectedInstallerExe) {
        if (-not (Remove-FileWithRetry -Path $ExpectedInstallerExe -Retries 12 -DelayMs 400)) {
            Write-Host "错误：无法覆盖安装包（文件被占用）：$ExpectedInstallerExe" -ForegroundColor Red
            Write-Host "请关闭/退出正在运行的安装程序或资源管理器预览后重试。" -ForegroundColor Yellow
            if (Test-Path -LiteralPath $variant.TempIss) { Remove-Item -LiteralPath $variant.TempIss -Force }
            Pause-IfNeeded
            exit 1
        }
    }

    $InnoLog = Join-Path $LogDir $variant.LogName
    Write-Host ("  详细日志：logs\{0}" -f $variant.LogName) -ForegroundColor Cyan
    & $InnoPath $variant.TempIss *>&1 | Out-File -FilePath $InnoLog -Encoding utf8
    $ExitCode = $LASTEXITCODE
    Write-ToolLogSummary -Title ("Inno Setup - " + $variant.Name) -LogPath $InnoLog

    if (Test-Path -LiteralPath $variant.TempIss) {
        Remove-Item -LiteralPath $variant.TempIss -Force
    }

    if ($ExitCode -ne 0 -or -not (Test-Path -LiteralPath $ExpectedInstallerExe)) {
        Write-Host ("错误：安装包生成失败（{0}）" -f $variant.Name) -ForegroundColor Red
        Write-FullLogIfCi -Title ("Inno Setup - " + $variant.Name) -LogPath $InnoLog
        Pause-IfNeeded
        exit 1
    }
    Write-Host ("  安装包已生成：{0}" -f (Split-Path -Leaf $ExpectedInstallerExe)) -ForegroundColor Green
}

# 清理临时版本文件
$VersionTmpFile = (Join-Path $InstallerDir 'version.tmp')
if (Test-Path $VersionTmpFile) {
    Remove-Item $VersionTmpFile -Force
    Write-Host "  已清理临时版本文件" -ForegroundColor Cyan
}

Write-Host ""
Write-Host "========================================" -ForegroundColor Green
Write-Host "打包完成！" -ForegroundColor Green
Write-Host "========================================" -ForegroundColor Green
Write-Host "EXE 文件位置：installer\dist\" -ForegroundColor Cyan
Write-Host "安装包位置：installer\dist\installer\" -ForegroundColor Cyan
Write-Host "构建版本：$FinalVersion" -ForegroundColor Green
Write-Host ""
Pause-IfNeeded

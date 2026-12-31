<!-- @format -->

# GitHub Actions 构建与发布

本项目使用 GitHub Actions 自动化构建和发布流程。

## 🚀 使用方法

### 1. 标签发布（推荐）

```bash
# 创建并推送新标签
git tag Vx.y.z   # 例如：V3.0.0
git push origin Vx.y.z
```

这将：

-   自动提取版本号（去掉 V 前缀）
-   更新版本文件到你输入/标签携带的版本
-   构建所有程序和安装包
-   创建 GitHub Release
-   上传构建产物

### 2. 开发分支自动化 (dev)

向 `dev` 分支推送代码时会：

-   **自动递增版本号**：基于最新发布标签（Latest Tag）自动递增（如 `3.0.0` -> `3.0.0.1`）。
-   **测试版本标记**：自动带上 `-test` 后缀。
-   自动构建并创建 **Pre-release**。
-   方便开发者快速验证功能。

### 3. 手动触发（测试用）

1. 访问 [GitHub Actions](https://github.com/SpacJoy/Remote-Controls/actions)
2. 选择 "Build and Release Remote Controls" workflow
3. 点击 "Run workflow"
4. 输入版本号（如：x.y.z 或 x.y.z-test1）
5. 选择是否更新版本文件
6. 点击运行

## 📦 构建产物

每次构建会生成：

-   `RC-main.exe` - 主程序
-   `RC-GUI.exe` - 图形界面（带运行时版，win-x64 自包含单文件，无需预装 .NET 运行时）
-   `RC-GUI-NoRuntime.exe` - 图形界面（不带运行时版，框架依赖单文件，需自行安装 .NET 10 Desktop Runtime）
-   `RC-tray.exe` - 托盘程序
-   `Remote-Controls-Installer-{version}.exe` - 完整安装包（带运行时版）
-   `Remote-Controls-Installer-{version}-NoRuntime.exe` - 完整安装包（不带运行时版）

产物在工作流运行时会先生成在仓库目录的：

- `installer/dist/*.exe`
- `installer/dist/installer/*.exe`

## 🔧 构建环境

-   **操作系统**: Windows (windows-latest)
-   **版本同步**: 由 `installer/build_installer.ps1` 内置的 PowerShell 逻辑完成，无需 Python
-   **.NET SDK**: 10.0.x（用于发布新版 WPF GUI，win-x64 自包含单文件）
-   **打包工具**: Inno Setup 6

## ⚡ 快速测试

```bash
# 测试版本号提取（支持 -test 后缀）
git tag Vx.y.z-test
git push origin Vx.y.z-test

# 手动删除测试标签
git tag -d Vx.y.z-test
git push origin :refs/tags/Vx.y.z-test
```

## 📋 注意事项

1. **标签格式**: 必须以 `V` 开头（如 V3.0.0）
	- 以 `-test` (或 `-test1`, `-test2` 等) 结尾的标签或 **`dev` 分支的自动构建** 会发布为 GitHub **预发布（prerelease）**
2. **版本文件**: 打包脚本 `installer/build_installer.ps1` 会用内置 PowerShell 逻辑写入/更新版本文件（`src/python/version_info.py`、`version.txt`、新版 GUI 的 csproj 与窗口显示版本），不再需要 Python
4. **权限要求**: 需要仓库的 push 权限来创建 Release

## 🛠️ 故障排除

### 构建失败

-   检查依赖是否正确安装
-   查看构建日志中的错误信息

优先查看工作流里输出的 `logs/*.log`（例如 `build_main.log` / `dotnet_publish.log` / `inno_setup.log`）。
-   确认已安装 .NET 10 SDK（用于发布新版 GUI）

### 发布失败

-   检查 GITHUB_TOKEN 权限
-   确认标签格式正确
-   验证构建产物是否生成

### 版本冲突

-   确保标签版本唯一
-   手动触发时可以覆盖现有版本
-   `dev` 分支构建会自动跳过已存在的版本号，但建议保持最新标签版本规范

---

**实际工作流文件：**

- 构建与发布：[.github/workflows/build-and-release.yml](file:///d:/Code/Python/Remote-Controls/.github/workflows/build-and-release.yml)
- CI 自检：[.github/workflows/ci.yml](file:///d:/Code/Python/Remote-Controls/.github/workflows/ci.yml)

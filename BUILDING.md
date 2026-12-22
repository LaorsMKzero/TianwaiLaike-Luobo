# 编译源码 / Building from source

从仓库根目录在 PowerShell 中运行下列命令。将示例路径换成本机路径。编译只生成程序集，不部署到游戏目录。

## 开发环境

- Windows、[.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) 和 Python 3.12。基础项目面向 .NET Framework 4.7.2，HARAnimate 适配项目面向 4.8.1。
- [Lib.Harmony 2.3.3](https://www.nuget.org/packages/Lib.Harmony/2.3.3) 由 NuGet 还原，仅供构建。缺少对应 .NET Framework 目标包时，SDK 可通过 NuGet 获取引用程序集。首次还原需要可用的软件源或本地缓存。
- 健康界面的 [绘制脚本](Source/TWLK.HealthUI/card_icons.py) 用 Pillow 生成三个自有图标。验证环境采用 Python 3.12 和 Pillow 12.3.0；下例使用独立虚拟环境。
- 游戏引用需自行合法准备。**目标游戏是 RimWorld 1.7，编译验证使用的是来自 1.6 的兼容引用集**，不假定 1.7 安装目录下存在旧版的 Managed 文件夹。

## 基础构建：14 个工程

把 `TWLKGameRefs` 指向包含以下六个文件的本地目录，目录本身不用放在仓库内：

```text
Assembly-CSharp.dll
UnityEngine.dll
UnityEngine.CoreModule.dll
UnityEngine.IMGUIModule.dll
UnityEngine.TextRenderingModule.dll
UnityEngine.ImageConversionModule.dll
```

```powershell
py -3.12 -m venv .venv
$env:TWLKPython = (Resolve-Path '.venv/Scripts/python.exe').Path
& $env:TWLKPython -m pip install Pillow==12.3.0
$env:TWLKGameRefs = 'C:\ModRefs\RimWorld'
dotnet build TWLK.Core.slnf -c Release
```

如果没有 `py` 启动器，可将第一行的 `py -3.12` 替换为 `& '你的 Python 3.12 安装路径\python.exe'`。如果已有安装 Pillow 的环境，也可以直接将 `TWLKPython` 设为该环境的 Python 可执行文件完整路径。

如果只需编译主程序集，设置好 `TWLKGameRefs` 后执行 `dotnet build Source/TWLK/TWLK.csproj -c Release`，无需生成健康界面图标。

## 全部构建：16 个工程

沿用上面的环境，并额外提供两份兼容程序集的完整文件路径。Facial Animation 的编译验证使用其 1.6 兼容版本。

```powershell
$env:TWLKFacialAnimation = 'C:\ModRefs\FacialAnimation.dll'
$env:TWLKHARAnimate = 'C:\ModRefs\HARAnimate.dll'
dotnet build TWLK.sln -c Release
```

各工程通过项目引用关联。输出位于 `Source/<工程>/bin/Release/<目标框架>/`，生成的图标位于健康界面工程的 `obj/` 中。仓库内的三份 TSV 只记录编译需要的标识符、坐标和映射等数据。

本构建验证的是公开源码能否编译，不承诺与某一游戏发行版本逐字节一致。运行 Mod 还需要 [README 中列出的未收录内容](README.md)。

## English quick start

Use Windows, the .NET 8 SDK, Python 3.12 and Pillow. Run the PowerShell examples above from the repository root with your own paths. Set `TWLKGameRefs` to a directory containing the six legally obtained references listed above. The mod targets RimWorld 1.7; the tested compile-time references are compatible 1.6 assemblies.

Build `TWLK.Core.slnf` for 14 projects, or set `TWLKFacialAnimation` and `TWLKHARAnimate` to the two additional DLL files and build `TWLK.sln` for all 16. No installed TWLK binaries are required to build. Outputs stay in each project's `bin/Release` directory. They are not a complete mod.

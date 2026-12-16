# GifCapture

快速捕获桌面区域并将其直接保存为 .GIF 文件。

- 截取/录制指定的窗口
- 截取/录制指定的区域
- 多显示器环境下，截取/录制指定的屏幕
- 全局快捷键、开机自启动、自定义保存目录

GifCapture can capture an area of your desktop and save it directly as .GIF / .PNG.

- Capture/record a specified window
- Capture/record a specified region
- Capture/record a specified screen in a multi-monitor setup
- Global hotkeys, launch at Windows startup, configurable save folder

<a href="https://www.microsoft.com/store/productId/9NLD1KTJWXH4"><img src="./microsoft.svg" height="58" width="180" alt="get from microsoft store"></a>

![](./gifcapture.gif)

## 功能 Features

- **截取** 窗口 / 区域 / 屏幕，保存为 PNG 到桌面或自定义目录。
- **录制** 窗口 / 区域 / 屏幕，生成 GIF（可选 256 色 / 16 色）。
- **设置菜单**（窗口菜单栏和托盘右键菜单）：
  - 快捷键设置：为 7 个操作分别设置全局快捷键（截取/录制 窗口、区域、屏幕，停止录制）。点击输入框后按下组合键即可录入，按 `Esc` 清除。
  - 开机自启动：写入当前用户的注册表启动项。
  - 打开保存目录：在资源管理器中打开输出目录。
  - 关于。
- 延迟截图（0/2/4/6/8 秒）、是否包含鼠标、帧率、图像质量等选项会自动保存到 `%AppData%\GifCapture\settings.json`。

默认快捷键（均在设置中可改）：

| 操作 | 默认快捷键 |
|---|---|
| 截取窗口 | `Ctrl+Alt+Shift+W` |
| 截取区域 | `Ctrl+Alt+Shift+R` |
| 截取屏幕 | `Ctrl+Alt+Shift+S` |
| 录制窗口 | `Ctrl+Alt+Shift+A` |
| 录制区域 | `Ctrl+Alt+Shift+D` |
| 录制屏幕 | `Ctrl+Alt+Shift+F` |
| 停止录制 | `Ctrl+Alt+Shift+Q` |

> 若某快捷键已被其他程序占用，启动时会弹出冲突提示，请到“设置 → 快捷键设置”中更换。

## 项目结构 Projects

解决方案 `GifCapture.sln` 包含三个可编译项目：

| 项目 | 目标框架 | 说明 |
|---|---|---|
| `GifCapture` | .NET Framework 4.7.2 | 经典 WPF 版本 |
| `GifCapture.Net` | .NET 8 (`net8.0-windows10.0.17763.0`) | .NET 8 版本，带图像质量选项与完整设置菜单 |
| `AnimatedGif` | .NET Standard 2.0 | GIF 编码库（源自 ShareX，GPL v3） |

`GifCapture.Net` 与 `GifCapture` 共用大部分源码，但前者额外支持图像质量设置与本页所述的设置菜单。

`Illustrator/` 中存放界面图标的 Adobe Illustrator 源文件。

## 环境与构建 Build

需要 Windows + .NET SDK（当前使用 11.0.101 编译通过）。

`GifCapture`（net472）需要 .NET Framework 4.7.2 Developer Pack（含引用程序集）；
`GifCapture.Net`（net8.0）需要 **.NET 8 Desktop Runtime** 才能在本地运行：

```powershell
winget install --id Microsoft.DotNet.DesktopRuntime.8 --exact --accept-source-agreements --accept-package-agreements
```

编译（在仓库根目录执行）：

```bash
dotnet build GifCapture/GifCapture.csproj -v minimal
dotnet build GifCapture.Net/GifCapture.Net.csproj -v minimal
```

> 注：`GifCapture.sln` 中还引用了 `AppStoreInstaller/AppStoreInstaller.wapproj`（Microsoft Store 打包工程），该目录未随源码提供，因此整个解决方案直接构建会报 `MSB4025`；请按上面的命令单独构建两个主项目。

如果只想临时运行 .NET 8 版本而不安装 .NET 8 运行时，可使用主版本滚动前向：

```bash
DOTNET_ROLL_FORWARD=Major dotnet run --project GifCapture.Net/GifCapture.Net.csproj
```

## 仓库 Repository

https://github.com/Tudorlin/GifCapture


原作者打赏：
## Donate

Thank you for your donation, it will help the subsequent development, donations will be used for hardware, software, server hosting and other expenses.

Thanks again for your support!

![](./icons8-paypal-48.png)
[PayPal](https://paypal.me/chenjing9412)

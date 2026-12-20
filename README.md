# 高考倒计时

Windows 桌面控件，基于 WinUI 3。启动后从通知区打开设置，分别配置软件行为，以及合并式、百位、十位和个位的外观。

- 倒计时按本地日历日期计算，显示范围为 0–999 天。首次启动的目标日期为最近一个尚未过去的 6 月 7 日。
- 开启拖动模式并点击「应用」后，可直接拖动桌面数字。松手保存位置。关闭拖动模式后，数字置底并允许鼠标点击穿透。
- 字体可填写已安装的字体家族名，也可选择 TTF、OTF、TTC 或 OTC 文件。文件模式会记住源文件路径。
- 打包运行时，JSON 位于 `%LOCALAPPDATA%\Packages\<包系列名>\LocalCache\Local\GKCount\<包系列名>\settings.json`。合并式和分离式分别保存外观和位置。

## 开发

需要 .NET 11 SDK 和 WinApp CLI。从仓库根目录执行 JIT 构建和启动。

```powershell
dotnet build .\GKCount\GKCount.csproj -p:PublishAot=false
winapp run .\GKCount\GKCount.csproj -p PublishAot=false --devtools off
```

配置了 NativeAOT 工具链的机器可使用以下命令发布并启动。

```powershell
winapp run .\GKCount\GKCount.csproj --aot -c Release --arch x64 --devtools off
```

## CI 安装包

推送到 `main`、针对 `main` 创建拉取请求，或手动运行 GitHub Actions 中的 **Build x64 Native AOT package**，都会构建 x64 Native AOT MSIX。工作流产物 ZIP 包含 MSIX、公钥证书和[安装说明](安装说明.md)。从仓库的 **Actions** 页面进入成功的工作流运行后，在 **Artifacts** 下载 ZIP。

CI 为每次构建生成新的签名证书；安装时需要导入 ZIP 中与 MSIX 配套的 `.cer`。签名私钥只在构建过程中短暂存在于 runner，不会提交或作为产物上传。

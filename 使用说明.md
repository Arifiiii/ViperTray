# 毒蝰终极版托盘工具

这是面向雷蛇毒蝰终极版的 Windows 10/11 x64 小工具。它借助 Windows 自带的 HID 驱动与鼠标通信，运行时可退出 Razer Synapse。

## 使用

1. 双击 `ViperTray.exe`。程序启动后驻留在任务栏通知区域，图标可能收在 `^` 菜单里。
2. 将光标悬停在电池图标上查看电量、充电状态和当前 DPI。程序每 30 秒读取一次，右键菜单也可以手动刷新。
3. 右键选择「调整 DPI」，可以应用 `400`、`800`、`1600`、`3200`，或输入 `100–20000` 内的自定义数值。预设和自定义都会将 X、Y 两轴设为相同值，界面会显示鼠标实际回读到的 DPI。
4. 要在登录 Windows 后自动运行，右键托盘图标勾选「开机自启」。再次点击即可关闭。此设置仅对当前账户生效，默认关闭。移动程序后，请在新位置重新勾选。
5. 要结束后台进程，在托盘菜单选择「退出」。

可执行文件需要 [.NET 10 Desktop Runtime（Windows x64）](https://dotnet.microsoft.com/download/dotnet/10.0)。本机已有对应的 Windows Desktop Runtime 时可直接启动。程序默认手动启动。

## 连接

识别 USB 直连 `1532:007A` 和原装 2.4 GHz 接收器 `1532:007B`。鼠标未响应时，可移动鼠标唤醒后选择「立即刷新」。如果雷云正在查询同一设备，可从托盘退出雷云后再试。

首版已在 2.4 GHz 无线连接下验证电量读取、DPI 写入与回读，并恢复了测试前的 DPI。USB 有线模式已实现，尚未实机验证。

## 从源码编译

在解压后的源码目录使用 .NET 10 SDK 执行以下命令。

```powershell
dotnet publish .\ViperTray.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:EnableSingleFileAnalyzer=false -p:DebugType=none -o .\publish
```

`TrayContext.cs` 管理托盘和后台轮询，`ViperMouse.cs` 管理设备读取和 DPI 写入后的回读，`RazerReport.cs` 定义设备报文，`WindowsHid.cs` 调用 Windows HID API。项目没有第三方 NuGet 依赖。

协议参考 [OpenRazer 的鼠标驱动](https://github.com/openrazer/openrazer/blob/master/driver/razermouse_driver.c)、[Razer 指令定义](https://github.com/openrazer/openrazer/blob/master/driver/razerchromacommon.c) 和 [OpenMouse 的毒蝰终极版测试记录](https://github.com/OpenMouse-Project/mouse-protocol/blob/main/docs/razer-testing.md#transaction-ids-audited-against-openrazer)。Windows 通信接口见 [Microsoft HID Feature Report 文档](https://learn.microsoft.com/windows-hardware/drivers/ddi/hidsdi/nf-hidsdi-hidd_getfeature)。

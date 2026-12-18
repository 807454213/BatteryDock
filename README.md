# 电量坞 · BatteryDock

一个常驻 Windows 托盘的蓝牙电量工具。托盘数字显示已连接设备中的最低电量，桌面小组件可以同时显示耳机、键盘和其他外设。

**[下载最新版](https://github.com/807454213/BatteryDock/releases/latest)** · Windows 10 / 11 · 中文界面 · 解压即用

<p>
  <img src="docs/day.png" alt="电量坞浅色主面板，显示耳机和键盘电量及监测设置" width="46%">
  <img src="docs/night.png" alt="电量坞夜间模式" width="46%">
</p>

## 开始使用

1. 在 Windows 蓝牙设置中配对并连接外设。
2. 从 Releases 下载 `BatteryDock-v0.7.0-win.zip`，解压到准备长期使用的文件夹，运行 **电量坞.exe**。
3. 打开 **管理设备**，勾选希望监测的设备。首次使用默认显示漫步者 W820NB 和 AOC GK300/93。可以取消勾选，或选择 **恢复默认设备**。
4. 需要常驻时开启 **开机自启**。关闭面板会收起到托盘，单击托盘数字可重新打开。选择 **退出** 可完全关闭。

从旧版升级时，先从托盘退出旧版，再用新版替换原位置的程序。设置沿用旧版。如果更改程序位置，请在新位置重新开启自启。

## 看电量和设置提醒

- **管理设备**可以选择 1 至 6 台。主面板每页显示两台，点击页码旁的箭头翻页。桌面小组件显示所有选中的设备。
- **自动刷新**会在设备连接、断开或电脑从睡眠中恢复后重读 Windows 记录。连续通知会合并，通常在最后一条通知约 3 秒后更新。定时刷新可选 30 秒、1 分钟或 5 分钟，默认 1 分钟。
- **低电量提醒**默认在 20% 及以下触发，也可选 10%、30%、40% 或关闭。每台设备单独计时，持续低电量时每 30 分钟最多提醒一次。关闭通知后仍保留 20% 的低电量颜色提示。
- **桌面小组件**可以拖动、右键置顶、打开面板或立即刷新。右上角的 × 只会隐藏小组件。夜间模式会同步应用到面板、小组件和右键菜单。

<p>
  <img src="docs/widget-day.png" alt="浅色桌面小组件" width="312">
  <img src="docs/widget-night.png" alt="深色桌面小组件" width="312">
</p>

截图使用示例读数。

## 支持范围

已适配漫步者 W820NB 的经典蓝牙连接和 AOC GK300/93 的蓝牙模式。其他设备能否出现在菜单中，取决于 Windows 是否在对应的蓝牙设备节点上提供有效的电量记录。连接后可点击 **立即刷新**，再打开 **管理设备** 查看。暂不支持专用 2.4 GHz 接收器、有线模式或充电状态。

Windows 的记录有时会滞后，界面时间表示程序读取系统记录的时间。确认已断开时隐藏旧电量。连接状态未知时会明确标记，相关读数不参与托盘最低电量计算，也不会触发提醒。两款预设设备按型号归组，同型号多台设备共用一个预设位置。

## 数据和自启

应用不联网，不上传设备数据，不记录电量历史。设置保存在 `%LOCALAPPDATA%\BatteryDock\widget.json`，包括界面偏好、刷新频率、提醒阈值、所选设备名称与标识。通用设备使用哈希标识，配置中不保存原始蓝牙地址。开启自启时，程序在当前用户的启动文件夹创建 `电量坞.lnk`，登录后以 `--background` 运行。

排查问题时可手动导出选中设备的 JSON 记录。导出包含设备名称和本地标识，请在分享前检查内容。目标文件必须尚不存在。

```powershell
$report = Join-Path $env:TEMP ('BatteryDock-' + [guid]::NewGuid() + '.json')
Start-Process -FilePath '.\电量坞.exe' -ArgumentList '--diagnose', ('"' + $report + '"') -Wait
Get-Content -LiteralPath $report -Encoding UTF8
```

## 从源码构建

使用 Windows 自带的 .NET Framework 编译器、WinForms 和系统 WinRT 元数据，无需 NuGet 包。建议使用带 .NET Framework 4.8 的 Windows 10 或 11。在仓库根目录打开 PowerShell 后执行以下命令。

```powershell
.\test.ps1
.\build.ps1
```

构建结果为根目录的 `电量坞.exe`。可用 `-OutputPath` 指定另一个输出路径。测试使用模拟的设备记录和临时配置，不会改变蓝牙配对或自启设置。

- [BatteryReader.cs](source/BatteryReader.cs) 读取 Windows 设备属性，合并同一设备的多个蓝牙配置文件。
- [DeviceConnectionWatcher.cs](source/DeviceConnectionWatcher.cs) 监听已配对设备的连接状态。
- [Monitor.cs](source/Monitor.cs) 处理设备选择、托盘摘要与提醒冷却。
- [Program.cs](source/Program.cs) 和 [DesktopWidget.cs](source/DesktopWidget.cs) 共用每轮的读取结果。

电量属性读取思路参考 [2.4G-battery-viewer](https://github.com/yszyszysz233/2.4G-battery-viewer/blob/main/bt_battery.py)。该属性并非公开稳定的系统接口，兼容性可能因 Windows 或驱动版本变化。连接监听参考 Microsoft 的 [DeviceWatcher](https://learn.microsoft.com/en-us/uwp/api/windows.devices.enumeration.devicewatcher) 和 [蓝牙设备标志定义](https://github.com/microsoft/win32metadata/blob/main/generation/WinSDK/RecompiledIdlHeaders/shared/bthdef.h)。

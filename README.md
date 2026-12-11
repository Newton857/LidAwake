# LidAwake

Windows 10/11 笔记本合盖不睡眠与暗屏挂机托盘工具，面向 S0 Modern Standby 与后台 / AI Agent 长时间运行场景，内置 WebGL Apple Liquid Glass 液态玻璃界面。

## 界面预览

| 深色液态玻璃（Dark） | 浅色液态玻璃（Light） |
| :---: | :---: |
| ![LidAwake Dark Liquid Glass](assets/glass-dark.png) | ![LidAwake Light Liquid Glass](assets/glass-light.png) |

## 核心特性

- **S0 Modern Standby 防待机 / 防冻结**：接管当前电源计划的插电（AC）与电池（DC）合盖策略，并持有 Windows 内核电源请求锁（`PowerCreateRequest` + `SetThreadExecutionState`）；正常退出或异常崩溃重启时自动还原系统原始合盖策略。
- **独立暗屏挂机模式**：以 0% 亮度纯黑遮罩熄灭显示画面，避免传统 `SC_MONITORPOWER` 引发 S0 假死或断网；与合盖不睡眠开关相互解耦，任意按键或点击即可恢复。
- **10% 低电量自动保护**：电池电量低于 10% 时自动关闭合盖不睡眠并交还系统默认策略，保留 Windows 2% 底线休眠保护不过放。
- **WebView2 + WebGL Apple Liquid Glass UI**：支持深色 / 浅色双主题、「透视桌面 / 壁纸折射」双背板、指针按压折射形变与背景自适应文字反色，并提供 3 套托盘图标（猫头鹰 / 咖啡杯 / 闪电月亮）。
- **无痛自动降级**：目标机未安装 Edge WebView2 Runtime 时自动回退到经典 WinForms 弹窗（亦可通过 `--classic-ui` 参数手动启用），不崩溃、不依赖额外运行时安装包。
- **系统实时核验**：状态面板直接读取并展示 Windows 内核合盖策略、防冻结锁状态与当前供电方式（AC / DC）。

## 普通用户使用

1. 前往仓库右侧 **Releases** 页面下载 `LidAwake-v1.0.0-win-x64.zip`。
2. 解压到任意文件夹，双击运行 `LidAwake.exe`（程序将驻留在系统托盘，左键单击图标打开面板，右键打开快捷菜单）。
3. **SmartScreen 提示说明**：由于未购买商业代码签名证书，Windows 首次运行时可能弹出「Windows 已保护你的电脑」拦截提示，点击 **更多信息 → 仍要运行** 即可。

### 系统要求

- **操作系统**：Windows 10 / Windows 11（x64 笔记本）
- **基础运行环境**：Windows 自带 `.NET Framework 4.x`
- **Liquid Glass 界面**：需系统已安装 Microsoft Edge WebView2 Runtime（Windows 11 默认内置；缺失时自动降级为经典 WinForms 界面）

## 开发者从源码编译

无需安装 Visual Studio，仅依赖 Windows 自带 `.NET Framework 4.x` 的 `csc.exe` 与 PowerShell。首次构建时会自动从 NuGet 拉取 `Microsoft.Web.WebView2` 依赖并缓存至 `LidAwake\deps\`：

- **正式编译并部署到 `%LOCALAPPDATA%\LidAwake`**：

  ```powershell
  powershell -NoProfile -ExecutionPolicy Bypass -File .\LidAwake\build.ps1
  ```

- **仅编译独立测试版（输出 `LidAwake\LidAwake-Test.exe`，不覆盖正式版）**：

  ```powershell
  powershell -NoProfile -ExecutionPolicy Bypass -File .\LidAwake\build.ps1 -TestOnly
  ```

### 可选启动参数

- `--startup`：静默启动并直接缩入系统托盘（开机自启使用）
- `--classic-ui`：强制使用经典 WinForms 状态面板

## 开源致谢与许可证

- `LidAwake/ui/glass.js` 基于 MIT 协议的 [Na2H2P2O7/liquid-glass-skill](https://github.com/Na2H2P2O7/liquid-glass-skill)（`Copyright (c) 2026 Jerome Chiao`）实现并适配。
- 本项目采用 [MIT License](LICENSE) 开源。

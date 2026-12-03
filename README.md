# 轻截 QingSnap

一个 Windows 原生截图工具。以小型 C++ 程序常驻托盘，接收系统快捷键；按需启动 C# / Windows Forms 界面与截图编辑器，关闭后立即退出编辑器进程。

![工作台](Assets/preview.png)

## 直接使用

普通用户请前往 [GitHub Releases](https://github.com/zhaichaofan3/QingSnap/releases/latest) 下载：

- [安装包（推荐）](https://github.com/zhaichaofan3/QingSnap/releases/download/v1.0.2/QingSnap-Setup-1.0.2-x64.exe)：按中文向导安装，无需管理员权限。
- [便携版 ZIP](https://github.com/zhaichaofan3/QingSnap/releases/download/v1.0.2/QingSnap-Portable-1.0.2-x64.zip)：解压后直接运行。
- [安装包 SHA-256](https://github.com/zhaichaofan3/QingSnap/releases/download/v1.0.2/QingSnap-Setup-1.0.2-x64.exe.sha256)：用于校验下载完整性。

双击安装包即可安装。默认安装在当前用户的 `%LOCALAPPDATA%\Programs\QingSnap`，无需管理员权限，可选择桌面快捷方式和开机启动；在 Windows 的“已安装的应用”中可卸载。覆盖升级保留偏好设置，卸载保留设置和已保存的截图。

也可以解压 `dist/轻截-Windows-x64.zip`，双击其中的 `QingSnap.exe` 使用便携版，保留 `QingSnap.Editor.exe` 在同一个文件夹。两种版本都适用于 Windows 10/11 x64，包含 .NET 10 桌面运行环境。

- 默认 Ctrl + 空格唤起；遇到占用会尝试 Ctrl + Shift + A，可录入 Ctrl、Alt、Shift、Win 组合键。系统保留的组合键无法强制抢占。
- 托盘右键菜单：截图、工作台、偏好设置、图片文件夹、退出。单击图标也可打开工作台。
- 开机启动默认关闭，可在设置中开启；使用当前用户的 Run 注册表项，静默进入托盘。请在开启后保留程序位置，移动后重新设置。
- 自动识别窗口与原生控件；按住 Alt 优先选整个窗口；支持自由框选、八个方向调整、拖动选区和方向键微调。
- 鼠标附近 8 倍像素放大镜，显示桌面坐标和 RGB 十六进制色值。
- 矩形、椭圆、箭头、画笔、文字、马赛克；可选颜色、粗细，支持撤销与重做。
- Enter / 双击完成，默认自动复制最终标注图片；Ctrl + C 强制复制，Ctrl + S 另存为 PNG / JPEG。可选择同时自动保存 PNG。
- 取消另存为、保存失败、剪贴板暂时被占用时保留编辑内容，可重试。两个自动输出均关闭时，完成会弹出另存为。

截图、设置和错误日志均在本机处理；无应用网络请求、登录或遥测。设置在 `%LOCALAPPDATA%\QingSnap\settings.json`，驻留程序的快捷键在同目录 `host.ini`。详细用法见 `使用说明.txt`。

## 资源与验证

测试环境：Windows 11 x64，2560 × 1600，175% 缩放。1.0.2 原生托盘待机实测工作集约 6–7 MiB，专用内存约 1–1.3 MiB，60 秒采样 CPU 时间增量为 0。原版同机工作集约 10.48 MiB。数据随系统、托盘通知等状态变化；这些是实测结果，并非所有电脑的保证值。

关闭或最小化工作台会释放整个界面进程；后台只保留系统消息驱动的 C++ 托盘，无应用定时器、轮询或持续截图。托盘仅在需要时加载 Shell API，不创建输入法上下文，冷页采用低内存优先级。截图编辑器保留正常响应优先级，截图完成后退出；从工作台截图后取消会重新显示工作台。

编辑器关闭单文件内部压缩，以增加磁盘体积换取更低运行内存；工作台约从 121 MiB 降至 52 MiB。选区共享桌面原图，导出时才复制像素；分块绘制缓冲限制在约 1 MiB，放大镜局部更新，马赛克缓存采样，避免每次鼠标移动重画整个屏幕。

完整说明见 [性能优化报告](性能优化报告.md)。原始对照记录在 `artifacts/baseline-standby/`、`artifacts/baseline/`；最终版本待机、绘制基准和功能验证记录分别在 `artifacts/final-standby/`、`artifacts/final-performance/`、`artifacts/awake-verification/`。电脑唤醒后，同一份 1.0.2 发布程序的 21 项检查全部通过，包括此前受桌面不可读取影响的真实截图、屏幕上的 UI 像素和完整标注保存流程；离屏像素对比、裁剪与马赛克、窗口反复释放、指针状态、DPI 布局等也通过。

唤醒后还完成了 9 次真实截图取消及 3 次工作台最小化，操作前后后台工作集均约 7 MiB，编辑器残留为 0，追加 30 秒待机 CPU 时间增量为 0。记录见 `artifacts/awake-standby/standby.json`。

1.0.1 修复了圆角按钮未完整绘制背景造成的黑块与开关残影，截图开始时误用四向移动指针的问题，以及高 DPI 布局完成后窗口可能超出工作区的问题。新增验证直接抓取实际显示器画面，检查三个页面及按钮悬停、开关切换后的像素；校验 Windows 光标的中心落点、移动/八方向调整/文字/工具栏状态，并模拟 96–240 DPI 布局以验证窗口与控件完整显示。主页预览来自实际屏幕。

自动选区按窗口和原生控件边界工作，网页内部元素和游戏画面可手动框选。多屏负坐标已做几何验证；混合 DPI 的实际多屏设备尚未实测。受系统保护的画面可能显示为空白。

## 构建

需要 .NET 10 SDK、Visual Studio 2022 C++ x64 构建工具和 Windows 10/11 SDK。应用不依赖第三方 NuGet UI 库。

```powershell
.\verify.ps1                 # 编译与应用内验证
.\publish.ps1                # 完整运行环境 + 原生托盘，生成 ZIP
.\publish.ps1 -Small         # 精简版，目标机器需已安装 .NET 10 Desktop Runtime x64
.\build-installer.ps1        # 完整发布文件生成中文 EXE 安装包，需要 Inno Setup 6.5+
```

打包前退出正在运行的同目录轻截，以免可执行文件被占用。源码文件分别在 `Core/`、`UI/`、`NativeHost/` 和 `Tests/`。此项目以 `QingSnap` 为独立仓库根目录，构建不依赖其他应用项目。

安装包定义位于 `Installer/QingSnap.iss`，简体中文翻译取自 Inno Setup 6.7.4 源码的 `Files/Languages/Unofficial/ChineseSimplified.isl`。品牌图像由 `Installer/New-WizardArtwork.ps1` 生成。安装包会在覆盖文件前关闭空闲托盘；如果编辑器仍然打开，会要求先完成或取消截图，避免丢失未保存内容。安装和卸载均不添加后台服务。

验证发布包及原生程序协作：先运行 `QingSnap.exe --startup`，再执行：

```powershell
.\QingSnap.Editor.exe --self-test --host-integration --output artifacts
```

验证通过应用内部事件执行操作，不向桌面注入鼠标或键盘输入。验证中的真实截图使用本地生成的测试画面，并把结果写入指定目录。普通验证不会修改开机启动配置或系统剪贴板；快捷键冲突测试结束后恢复原绑定。

MIT License。完整发布包中包含 .NET 对应许可及第三方声明。

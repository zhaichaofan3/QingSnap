# 安装包构建

执行 `publish.ps1` 生成完整版，再执行 `build-installer.ps1`。后者可通过 `-Compiler` 指定 Inno Setup 6.5+ 的 `ISCC.exe`，输出带版本号的 EXE 与 SHA-256 文件。安装包不重新编译已验证的应用程序。

默认只为当前用户安装；无 UAC 提权、无附加服务。已有设置位于 `%LOCALAPPDATA%\QingSnap`，不属于安装和卸载目标。安装可选择桌面快捷方式及静默自启动，默认读取当前的自启动状态。卸载只移除指向本次安装路径的自启动项，避免误删另一个便携版的设置。

`ChineseSimplified.isl` 来自 Inno Setup 6.7.4 的官方源码仓库：
https://github.com/jrsoftware/issrc/blob/is-6_7_4/Files/Languages/Unofficial/ChineseSimplified.isl

此翻译为 Inno Setup 的用户贡献简体中文翻译，文件内保留原作者信息。向导背景和图标由本项目的 `New-WizardArtwork.ps1` 生成，可重新生成。

验证实际安装包时应使用带空格和中文的临时安装目录，检查安装文件哈希、快捷方式、自启动、空闲托盘覆盖升级、正在编辑时拒绝升级，以及卸载清理和设置保留。不要在已有正式安装的相同用户配置上运行自动安装/卸载测试。

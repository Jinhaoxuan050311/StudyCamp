# StudyCamp · 学习营地

给 Windows 桌面贴一张会升级的学习便签。点击课程展开进度条，完成一项练习就能获得经验。一个可执行文件同时提供原生桌面便签和本机浏览器看板。

**Windows 10 / 11 · .NET Framework 4.8 · 中文界面 · MIT**

**[下载 Windows 免安装版 · v1.0.0](https://github.com/Jinhaoxuan050311/StudyCamp/releases/download/v1.0.0/StudyCamp-1.0.0-Windows.zip)**　|　[发行说明与 SHA-256 校验](https://github.com/Jinhaoxuan050311/StudyCamp/releases/tag/v1.0.0)

下载 ZIP 后全部解压，打开 `StudyCamp` 文件夹，双击 `StudyCamp.exe`。无需注册或编译。

<img src="docs/expanded.png" width="318" alt="考试课按课件、习题、模考展开"> <img src="docs/practice.png" width="318" alt="长期练习按本级挑战和技能展开">

*截图使用虚构示例。首次启动时所有完成次数均为零。*

## 三步开始

1. 解压 Windows 分享包，双击 `StudyCamp.exe`。首次创建数据时会自动打开浏览器看板。只有源码时，先运行下方构建命令。
2. 在课程卡片点「设置」，把示例改为自己的课程、任务总数和考试结束时间。示例作业可以直接编辑或删除。
3. 每完成并核对一项任务，在相应项目点「+10 XP」。便签约两秒更新一次。点减号可撤回。

点击便签右上角「打开看板」可以随时返回。拖动便签调整位置，点击课程展开或收起。超过三门课时点击顶部「换页」。需要退出时，在便签或托盘图标上右键选择「退出便签」。

![学习营地本机课程看板](docs/dashboard.png)

## 如何计分

| 模式 | 计算方式 |
| --- | --- |
| 考试课 | 三项完成率分别乘权重再相加。默认课件 30%、习题 40%、模考 30%，可自定义名称和权重，总和需要等于 100%。 |
| 掌握自测 | 每满 10% 升一级，从 Lv.0 到 Lv.9。三个项目全部完成后，逐项确认能独立完成的自测，全部通过解锁 Lv.10。满级只表示通过自己的计划。 |
| 长期练习 | 自定义四个技能，每次练习加 10 XP，每 50 XP 升一级，从 Lv.1 起持续升级。进度条显示本级经验，累计经验保留。 |
| 倒计时 | 填写考试的**结束时间**。按电脑本地日历日期计算，当天显示「今天考试」，结束后隐藏。留空即不显示。 |
| 作业 | 按截止时间排列，填写课程、提交方式及要求。勾选表示自己已提交，程序不会向学校发送作业。 |

举例来说，完成 8/10 份课件、4/8 组习题和 1/3 套模考，进度为 24% + 20% + 10% = **54.0%**。课程支持 1 至 12 门，作业最多 200 项。

## 数据与备份

- 默认数据文件为 `%LOCALAPPDATA%\StudyCampOpen\state.json`。上一次有效保存会留在 `state.json.bak`。右键便签可以打开数据目录。
- 换电脑时，先在旧机点「升级规则与备份 → 导出数据」，再在新机选择「导入备份」。导入会覆盖目标机的课程、进度和作业，请先保留目标机的备份。
- 备份是明文 JSON。分享程序时请使用干净的发行包，不要附上自己的数据或运行中的看板地址。
- 便签和命令行共用本机文件。开源版没有内置云账号或跨设备自动合并。可以通过环境变量 `STUDYCAMP_DATA` 指定其他数据目录，重启后生效。使用同步盘时请一次只在一台电脑上编辑，等待同步完成再换机。
- 页面资源内嵌在程序中。看板只在打开时监听本机 `127.0.0.1` 的随机端口，链接包含本次运行的临时访问值。退出便签后，旧页面无法保存。重新启动时请从便签打开新页面。

## 从源码构建

在安装 .NET Framework 4.8 的 Windows 环境解压整个源码包，在项目根目录打开 PowerShell。

```powershell
.\build.cmd test
.\bin\StudyCamp.exe
```

只需要生成程序时运行 `build.cmd`。脚本使用系统自带 C# 编译器，生成桌面应用和可选的 `StudyCli.exe`。构建无需下载依赖，界面使用系统默认的现代浏览器。测试会在项目的 `.build` 目录使用隔离数据。

- [使用命令行与 AI 助手记录学习](docs/CLI.md)
- [故障排查与数据恢复](docs/TROUBLESHOOTING.md)
- [参与维护](CONTRIBUTING.md)
- [MIT 许可证](LICENSE)

## English quick start

StudyCamp is a Windows desktop study tracker with a Chinese interface. Run `StudyCamp.exe` from the extracted release or build with `build.cmd test`. Click **打开看板** to manage courses, practice, exams and assignments. Use **设置** to replace the fictional examples. Data stays on this PC. **升级规则与备份** offers JSON export and import. No hosted account is required.

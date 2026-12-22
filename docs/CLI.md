# 命令行与 AI 助手

`StudyCli.exe` 可以单独运行，与便签共享数据。普通用户直接使用便签即可。以下命令在程序所在目录执行，源码版请先进入 `bin`。

## 读取

```powershell
$state = .\StudyCli.exe read | ConvertFrom-Json
$state.revision
$state.courses | Select-Object id, title, mode
```

输出为 UTF-8 JSON，包含作业描述等个人内容。请勿把整个文件贴到公开讨论区。建议使用 PowerShell 7。旧版 Windows PowerShell 若显示中文乱码，可在当前终端设置 `[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)`。

## 增加一项

格式为 `StudyCli.exe add 课程ID 项目序号 当前版本号`。

- 课程 ID 从上面的读取结果取得，使用原大小写。
- 序号从 **1** 开始。考试课按 `stages` 数组顺序使用 1 到 3，长期练习按 `skills` 数组顺序使用 1 到 4。
- 成功后输出新状态。退出码 3 表示版本冲突，请重新读取并核对本次学习是否已经记录。退出码 2 表示参数、存储或课程状态有误。丢失响应时不要盲目重复执行。

例如，确认已完成默认数学课第一项中的一份课件后，执行以下命令。示例会写入真实进度。

```powershell
$before = .\StudyCli.exe read | ConvertFrom-Json
.\StudyCli.exe add math 1 $before.revision
.\StudyCli.exe read
```

如需修改课程、撤回或确认掌握自测，请在看板内操作。

## 可交给编程助手的说明

将下面这段话和本机工具位置提供给能使用本地命令行的助手。仅在你主动授权的学习对话中使用。

> 继续学习时，先用 StudyCli.exe read 核对当前课程、项目名称和版本。完成一项新任务并复盘后，只对这一项执行一次 add，再 read 确认。未完成、只看讲解、无法确定对应项目或不确定是否已记过时，先不要加分。遇到版本冲突先核对。不要把作业原文、个人资料或无关课程记录转发到其他服务。

## 记录约定

模型见 `src/Store.cs`。顶层包含 `version`、`revision`、`courses` 和 `assignments`。日期为本地时间，精度到分钟，可留空。每次成功保存后版本号加一。示例记录可以通过在空的测试目录设置 `STUDYCAMP_DATA` 并运行一次 `read` 生成。

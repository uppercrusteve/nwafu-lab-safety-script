# 西北农林科技大学实验室安全与考试系统刷课脚本

一键完成西北农林科技大学「实验室安全教育与考试系统」的三项任务：

- **安全学习 → 知识学习**：396 门课件
- **安全考试 → 刷题练习**：5703 道题
- **安全考试 → 在线考试**：应知应会实验室安全考试-学生（50 题，90 分及格）

本仓库为个人学习用途的非官方脚本，与学校官方无关。

## 使用方式

1. 下载仓库里的 `NWAFU-Lab-Safety.exe`（约 87 KB，免安装；如被 SmartScreen 拦截选“仍要运行”）。
2. 在浏览器登录 https://labcontrol.nwafu.edu.cn/，进入“安全教育与考试系统”。
3. 按 F12 打开 Console，运行：

```js
document.cookie.match(/System-Platform-Token=([^;]+)/)[1]
```

4. 双击打开 `NWAFU-Lab-Safety.exe`，把刚才的 36 位 Token 粘贴进输入框，点“▶ 一键全部完成”。

也可以不用 exe，直接在 PowerShell 里运行脚本：

```powershell
$env:LAB_TOKEN = '你的 System-Platform-Token'
node all_in_one.js                # 一键：学习 → 刷题 → 考试（已完成项自动跳过）
node all_in_one.js --check        # 只看总进度
```

要求 Node.js **18+**（使用内置 `fetch`，无第三方依赖）。exe 版本不需要安装任何运行时，双击即可。

## exe 界面说明

| 区域 | 说明 |
|---|---|
| Token 输入框 | 粘贴 `System-Platform-Token`；点“从剪贴板粘贴”可直接读剪贴板；点“显示”可查看原文 |
| 如何获取 Token | 弹出图文步骤，并把地址栏一键取 cookie 的代码复制到剪贴板 |
| 一键全部完成 | 自动跑学习 → 刷题 → 考试，已完成的自动跳过 |
| 只看状态 | 只读取学习、刷题、考试进度，不做任何修改 |
| 只刷学习 / 只刷题 / 只考试 | 单独运行某一步 |
| 停止 | 中断当前任务 |
| 允许重考 | 勾选后，已通过的考试会再开一次 |
| dry-run | 考试只匹配答案，不保存、不交卷 |

界面会实时显示学习、刷题、考试三个进度条，以及账号、积分、完成学时和实验室绑定状态。Token 过期会提示“5002 未登录”，在浏览器刷新登录页重新取一次即可。

## 参数（命令行版）

| 命令 | 作用 |
|---|---|
| `node all_in_one.js` | 一键：学习 → 刷题 → 考试 |
| `node all_in_one.js --check` | 查看总进度，不做修改 |
| `node all_in_one.js --only=learn` | 只完成安全学习 |
| `node all_in_one.js --only=practice` | 只完成刷题练习 |
| `node all_in_one.js --only=exam` | 只处理应知应会考试（已通过会跳过） |
| `node all_in_one.js --only=exam --retake` | 已通过后重新开考一次 |
| `node all_in_one.js --only=exam --dry-run` | 只打印匹配答案，不保存不交卷 |
| `node all_in_one.js --concurrency=20` | 并发数（默认 20） |

所有步骤都是幂等的：已学完的课件、已答对的题、已通过的考试都会跳过，可以反复运行。

## 三项任务是怎么做的

1. **安全学习（396 门）**：`courseware/learning/list` 取全部课件；`reportProgress` 每次最多累计 120 秒，补到 `minLearningDuration × 80%` 后调 `confirmCompletion` 确认完成。396 门包括 232 个视频和 164 个文档。
2. **刷题练习（5703 题，13 个知识点）**：`practice/panel` 取题号和答题状态；`elQuestionBank/list` 批量取 5554 题的 `correctAnswer`，其余 149 题用 `practice/questionDetail` 补齐；`practice/submit` 提交答案，返回 `answerStatus=1` 视为答对。
3. **应知应会考试（50 题）**：22 单选 + 8 多选 + 20 判断；用「题干 + 题型 + 选项集合」三重匹配题库，再按选项文字把答案映射到本次考试被打乱的字母；`answer/save` 全对后 `exam/submit` 交卷。题库有同题干不同答案的重复题时，会自动换下一个候选答案重试。

## 仓库文件

| 文件 | 说明 |
|---|---|
| `NWAFU-Lab-Safety.exe` | **Windows 一键刷课应用（免安装，推荐入口）** |
| [all_in_one.js](all_in_one.js) | Node.js 三合一综合脚本 |
| [src/](src/) | exe 的 C# 源码（Program.cs 界面 + LabApi.cs 接口逻辑） |
| [USAGE.md](USAGE.md) | 功能验证记录 |
| [legacy/](legacy/) | 早期三个单独脚本 |
| [LICENSE](LICENSE) | MIT License |

## 注意与限制

- 本脚本调用学校系统的 web 接口，不是官方 API；学校系统更新后接口或字段可能变化。
- 脚本不会保存账号密码，也不修改学习内容；Token 只通过环境变量或界面输入框传入。
- 学习时长上报、成绩、积分等最终以学校系统显示为准。
- 仅供学习交流；请只在自己有权使用的账号上使用，并自行确认符合学校规定。

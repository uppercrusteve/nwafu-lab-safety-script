# 西北农林科技大学实验室安全与考试系统刷课脚本

一键完成西北农林科技大学「实验室安全教育与考试系统」的三项任务：

- **安全学习 → 知识学习**：396 门课件
- **安全考试 → 刷题练习**：5703 道题
- **安全考试 → 在线考试**：应知应会实验室安全考试-学生（50 题，90 分及格）

本仓库为个人学习用途的非官方脚本，与学校官方无关。

## 使用情况（实测）

2026-12-18 ～ 2026-12-19 在 4 个葡萄酒学院 2025 级研究生账号上实测通过（为保护隐私，账号以 账号 1～4 代称）：

| # | 安全学习 | 刷题练习 | 应知应会考试 |
|---|---|---|---|
| 账号 1 | 396 / 396 已学完 | 5703 / 5703 全对 | 100 分，50/50，已通过 |
| 账号 2 | 396 / 396 已学完 | 5703 / 5703 全对 | 100 分，50/50，已通过 |
| 账号 3 | 396 / 396 已学完 | 5703 / 5703 全对 | 100 分，50/50，已通过 |
| 账号 4 | 396 / 396 已学完 | 5703 / 5703 全对 | 100 分，50/50，已通过 |

- 每个账号：学分 **65.5**，积分 **79.51**，刷题正确率 **100%**（错误 0）
- 每个账号的应知应会考试：**100 / 100 分**（50 题全对，及格 90 分）
- 4 个账号共完成：1584 门课件、22812 道刷题、200 道考试题
- 账号 1 的实验室绑定审批通过后，工作台显示“学时完成度 100%”；其余 3 个账号测试结束时停在“绑定实验室”选择界面，未点确认绑定。
- 成绩页显示单次考试用时约 **0 时 8 分**。

更完整的实测记录见 [USAGE.md](USAGE.md)。

## 要求

- Node.js **18+**（使用内置 `fetch`，无第三方依赖）
- 已登录学校统一身份认证，并打开了实验室安全教育与考试系统的浏览器

## 一键使用

```powershell
$env:LAB_TOKEN = '你的 System-Platform-Token'
node all_in_one.js                # 一键：学习 → 刷题 → 考试（已完成项自动跳过）
node all_in_one.js --check        # 只看总进度
```

Linux / macOS 可用 `export LAB_TOKEN='...'`，其余参数相同。

`LAB_TOKEN` 的取法：在已经登录的实验室安全教育与考试系统页面按 F12，Console 里执行

```js
document.cookie.split('; ').find(s => s.startsWith('System-Platform-Token=')).split('=')[1]
```

或者地址栏运行 `javascript:document.title=document.cookie;void 0`，从标签页标题里复制 `System-Platform-Token` 的值。
Token 只通过环境变量传入，不要提交到仓库；过期会返回 `5002 未登录`，重新登录后再取一次即可。

## 参数

| 命令 | 作用 |
|---|---|
| `node all_in_one.js` | 一键：学习 → 刷题 → 考试 |
| `node all_in_one.js --check` | 查看学习 / 刷题 / 考试的总进度，不做修改 |
| `node all_in_one.js --only=learn` | 只完成安全学习 |
| `node all_in_one.js --only=practice` | 只完成刷题练习 |
| `node all_in_one.js --only=exam` | 只处理应知应会考试（已通过会跳过） |
| `node all_in_one.js --only=exam --retake` | 已通过后重新开考一次 |
| `node all_in_one.js --only=exam --dry-run` | 只打印考试匹配到的答案，不保存不交卷 |
| `node all_in_one.js --concurrency=20` | 并发数（默认 20，也可用环境变量 `CONCURRENCY`） |
| `node all_in_one.js --token=...` | 直接传 token（也可用环境变量 `LAB_TOKEN`） |

所有步骤都是幂等的：已学完的课件、已答对的题、已通过的考试都会跳过，可以反复运行。

## 三项任务是怎么做的

1. **安全学习（396 门）**：`courseware/learning/list` 取全部课件；`reportProgress` 每次最多累计 120 秒，补到 `minLearningDuration × 80%` 后调 `confirmCompletion` 确认完成（`learnStatus=2`，累计学分和积分）。396 门包括 232 个视频和 164 个文档。
2. **刷题练习（5703 题，13 个知识点）**：`practice/panel` 取题号和答题状态；`elQuestionBank/list` 批量取 5554 题的 `correctAnswer`，其余 149 题用 `practice/questionDetail` 补齐；`practice/submit` 提交答案，返回 `answerStatus=1` 视为答对。
3. **应知应会考试（50 题）**：22 单选 + 8 多选 + 20 判断；用「题干 + 题型 + 选项集合」三重匹配题库，再按选项文字把答案映射到本次考试被打乱的字母；`answer/save` 全对（返回 1）后 `exam/submit` 交卷。题库存在同题干不同答案的重复题时，会按候选顺序自动换下一个答案重试。

## 仓库文件

| 文件 | 说明 |
|---|---|
| [all_in_one.js](all_in_one.js) | 三合一的一键综合脚本（推荐入口） |
| [USAGE.md](USAGE.md) | 实测使用情况与结果明细 |
| [legacy/lab_exam_auto.js](legacy/lab_exam_auto.js) | 早期：只处理应知应会考试 |
| [legacy/learn_all.js](legacy/learn_all.js) | 早期：只刷安全学习 |
| [legacy/practice_all.js](legacy/practice_all.js) | 早期：只刷题练习 |
| [LICENSE](LICENSE) | MIT License |

## 注意与限制

- 本脚本调用学校系统的 web 接口，不是官方 API；学校系统更新后接口或字段可能变化。
- 脚本不会保存账号密码，也不修改学习内容；它相当于在已登录的账号上快速完成点击操作。
- 学习时长上报、成绩、积分等最终以学校系统显示为准。
- 仅供学习交流；请只在自己有权使用的账号上使用，并自行确认符合学校规定。

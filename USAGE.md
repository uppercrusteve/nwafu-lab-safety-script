# 功能验证记录

本文只记录“脚本/应用功能是否可用”，不记录账号与个人身份。

## 已验证功能

| 功能 | 结果 |
|---|---|
| 登录检测（Token 有效性） | 有效 Token 能正常读取账号；过期 Token 提示“5002 未登录” |
| 一键全部完成 | 学习、刷题、考试顺序执行，已完成项自动跳过 |
| 只看状态 | 正确显示学习 396/396、刷题 5703/5703、考试已通过 |
| 安全学习 | 396 门课件全部标记“已学完”，累计学分 65.5 |
| 刷题练习 | 5703 题全部答对，错误 0，正确率 100% |
| 应知应会考试 | 50 题全部答对，100 分（及格 90 分），考试状态“已通过” |
| 重复运行 | 已完成的项不会重复操作 |
| 只考部分 | 支持只学习 / 只刷题 / 只考试，以及 dry-run |
| Windows 桌面版 | `NWAFU-Lab-Safety.exe` 编译通过，界面按钮与状态读取正常 |

## 接口验证

- 学习：`courseware/learning/list` → `reportProgress`（每次最多 120 秒）→ `confirmCompletion`（达到最低学时的 80% 即可确认）。
- 刷题：`practice/list` + `practice/panel` 取题 → `elQuestionBank/list` 批量取答案（5554 题）→ `practice/questionDetail` 补齐（149 题）→ `practice/submit`。
- 考试：`exam/list` 找考试 → `exam/start` → `review-sidebar` + `review-question` → `elQuestionBank/detail` 精确匹配题库 → `answer/save` → `exam/submit`。

## 已知注意事项

- Token 有效期有限，过期会返回 5002；重新登录后在页面 Console 里重新获取即可。
- 题库存在同题干、同选项但答案不同的重复题：脚本会按候选顺序自动换下一个答案重试。
- 批量提交偶发网络错误（fetch failed）时会自动重试补齐；最终统计以“已答对 = 总题数、错误 = 0”为准。

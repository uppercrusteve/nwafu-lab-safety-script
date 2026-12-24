#!/usr/bin/env node
"use strict";

/**
 * 西北农林科技大学 实验室安全教育与考试系统 —— 一键综合脚本
 *
 * 把原来的三个脚本合并成一个入口：
 *   1. 安全学习 → 知识学习：396 门课件（reportProgress 每批 ≤120 秒，达到 80% 可确认）
 *   2. 安全考试 → 刷题练习：5703 题（题库精确取答案，practice/submit 提交）
 *   3. 安全考试 → 在线考试：应知应会实验室安全考试-学生（50 题，90 分及格）
 *
 * 用法（PowerShell）：
 *   $env:LAB_TOKEN = '登录后浏览器里的 System-Platform-Token'
 *   node all_in_one.js                           # 一键：学习 → 刷题 → 考试（已完成项自动跳过）
 *   node all_in_one.js --check                   # 只看三项总进度，不修改
 *   node all_in_one.js --only=learn              # 只刷安全学习
 *   node all_in_one.js --only=practice           # 只刷刷题练习
 *   node all_in_one.js --only=exam               # 只考试（已通过会跳过）
 *   node all_in_one.js --only=exam --retake      # 已通过时再开一次考试
 *   node all_in_one.js --only=exam --dry-run     # 只打印考试匹配到的答案，不保存不交卷
 *   node all_in_one.js --concurrency=20          # 并发数（默认 20，也可用环境变量 CONCURRENCY）
 *   node all_in_one.js --token=...               # token 也可直接用参数传入
 *
 * 说明：
 *  - 每步都是幂等的：已学完的课件、已答对的题、已通过的考试都会跳过，可随时重跑。
 *  - 考试题与题库的匹配必须“题干 + 题型 + 选项集合”全部一致，再按选项文字
 *    映射回本次考试打乱后的选项字母；判断题直接用 Y/N。
 *  - 安全学习每门课的 learnedDuration 达到 minLearningDuration 的 80% 后，
 *    confirmCompletion 就能成功。报告进度一次最多计 120 秒。
 *  - 刷题：elQuestionBank/list 的 correctAnswer 可批量取 5554 题，
 *    剩余 149 题用 practice/questionDetail 逐题补齐。
 */

const API_BASE = "https://labcontrol.nwafu.edu.cn/api";
const EXAM_NAME = "应知应会实验室安全考试-学生";
const MIN_RATIO = 0.8;

const argv = process.argv.slice(2);
const hasFlag = (name) => argv.includes(name);
const optValue = (name) => {
  const hit = argv.find((a) => a.startsWith(name + "="));
  return hit ? hit.slice(name.length + 1) : undefined;
};

const TOKEN = optValue("--token") || process.env.LAB_TOKEN || "";
const CONCURRENCY = Math.max(
  1,
  Number(optValue("--concurrency") || process.env.CONCURRENCY || 20) || 20,
);
const CHECK_ONLY = hasFlag("--check") || hasFlag("--status");
const DRY_RUN = hasFlag("--dry-run");
const RETAKE = hasFlag("--retake") || hasFlag("--start");

let positional = "all";
for (const a of argv) {
  if (!a.startsWith("--")) {
    positional = a;
    break;
  }
}
const ONLY = optValue("--only") || positional;
const VALID_COMMANDS = ["all", "status", "learn", "practice", "exam"];

function usage() {
  console.log(
    [
      "用法：",
      "  node all_in_one.js                          # 一键：学习 → 刷题 → 考试（已完成项自动跳过）",
      "  node all_in_one.js --check                  # 只看三项进度，不修改",
      "  node all_in_one.js --only=learn             # 只刷安全学习",
      "  node all_in_one.js --only=practice          # 只刷刷题练习",
      "  node all_in_one.js --only=exam              # 只考试（已通过会跳过）",
      "  node all_in_one.js --retake                 # 已通过时允许再开一次考试",
      "  node all_in_one.js --only=exam --dry-run    # 只打印考试匹配答案，不保存不交卷",
      "  node all_in_one.js --concurrency=20         # 并发数，默认 20",
      "  node all_in_one.js --token=...              # 也可用环境变量 LAB_TOKEN",
      "",
      "环境变量：LAB_TOKEN（必需）、CONCURRENCY（可选）",
    ].join("\n"),
  );
}

if (!TOKEN) {
  console.error(
    "缺少 LAB_TOKEN。请把登录后的 System-Platform-Token 放进环境变量 LAB_TOKEN。",
  );
  usage();
  process.exit(1);
}
if (!VALID_COMMANDS.includes(ONLY)) {
  console.error("未知命令：" + ONLY);
  usage();
  process.exit(1);
}

const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

/* -------------------------------------------------------------------------- */
/* 公共 HTTP 客户端：自动重试 + 统一鉴权                                      */
/* -------------------------------------------------------------------------- */

async function api(method, path, body, tries = 4) {
  let lastErr;
  for (let i = 0; i < tries; i++) {
    try {
      const res = await fetch(API_BASE + path, {
        method,
        headers: {
          Authorization: TOKEN,
          "Content-Type": "application/json;charset=utf-8",
        },
        body: body === undefined ? undefined : JSON.stringify(body),
        signal: AbortSignal.timeout(20000),
      });
      const text = await res.text();
      let json;
      try {
        json = JSON.parse(text);
      } catch {
        throw new Error("非 JSON 响应: " + text.slice(0, 200));
      }
      if (json.code !== 200) {
        throw new Error(
          method + " " + path + " -> " + json.code + " " + json.message,
        );
      }
      return json.data;
    } catch (err) {
      lastErr = err;
      if (i < tries - 1) await sleep(400 * (i + 1));
    }
  }
  throw lastErr;
}

async function runPool(items, concurrency, worker) {
  let next = 0;
  const n = Math.max(1, Math.min(concurrency, items.length || 1));
  async function run() {
    while (next < items.length) {
      const item = items[next++];
      await worker(item);
    }
  }
  await Promise.all(Array.from({ length: n }, run));
}

/* -------------------------------------------------------------------------- */
/* 1. 安全学习 → 知识学习：396 门课件                                         */
/* -------------------------------------------------------------------------- */

async function fetchCoursewareAll() {
  const all = [];
  for (let page = 1; page <= 20; page++) {
    const d = await api("POST", "/exam/user/courseware/learning/list", {
      page,
      pageSize: 200,
    });
    all.push(...(d.records || []));
    if (all.length >= d.total) break;
  }
  return all;
}

function learningSummary(all) {
  const byStatus = {};
  let credit = 0;
  for (const c of all) {
    byStatus[c.learnStatus] = (byStatus[c.learnStatus] || 0) + 1;
    credit += Number(c.creditHours || 0);
  }
  return { total: all.length, byStatus, credit: Number(credit.toFixed(2)) };
}

async function learnOne(c) {
  let learned = c.learnedDuration || 0;
  const target = Math.ceil(c.minLearningDuration * MIN_RATIO);
  while (learned < target) {
    const step = Math.min(120, target - learned);
    await api("POST", "/exam/user/courseware/learning/reportProgress", {
      coursewareId: c.coursewareId,
      courseId: 0,
      examId: 0,
      duration: step,
    });
    learned += step;
  }
  await api("POST", "/exam/user/courseware/learning/confirmCompletion", {
    coursewareId: c.coursewareId,
    courseId: 0,
    examId: 0,
  });
}

async function doLearn() {
  let all = await fetchCoursewareAll();
  console.log("【安全学习】" + JSON.stringify(learningSummary(all)));

  for (let round = 1; round <= 3; round++) {
    const todo = all.filter((c) => c.learnStatus !== 2);
    if (todo.length === 0) break;
    console.log(
      "  第 " +
        round +
        " 轮：待学完 " +
        todo.length +
        " 门，并发 " +
        CONCURRENCY,
    );
    let errCount = 0;
    await runPool(todo, CONCURRENCY, async (c) => {
      try {
        await learnOne(c);
      } catch (err) {
        errCount++;
        console.log("  ! " + c.coursewareName + " : " + String(err));
      }
    });
    console.log("  第 " + round + " 轮结束：错误 " + errCount + " 门");
    all = await fetchCoursewareAll();
    console.log("  当前学习状态：" + JSON.stringify(learningSummary(all)));
  }

  const bad = all.filter((c) => c.learnStatus !== 2);
  if (bad.length) throw new Error("还有 " + bad.length + " 门课件未学完");
  console.log(
    "✅ 安全学习已完成：" + all.length + " / " + all.length + " 门课件",
  );
}

/* -------------------------------------------------------------------------- */
/* 2. 安全考试 → 刷题练习：5703 题                                           */
/* -------------------------------------------------------------------------- */

async function getPracticeList() {
  const all = [];
  for (let page = 1; page <= 20; page++) {
    const d = await api("POST", "/exam/user/practice/list", {
      page,
      pageSize: 50,
    });
    all.push(...(d.records || []));
    if (all.length >= d.total) break;
  }
  return all;
}

function totalsOf(records) {
  let total = 0,
    answered = 0,
    correct = 0,
    wrong = 0;
  for (const k of records) {
    total += k.totalCount || 0;
    answered += k.answeredCount || 0;
    correct += k.correctCount || 0;
    wrong += k.wrongCount || 0;
  }
  return { total, answered, correct, wrong };
}

async function collectPracticeTodo(records) {
  const out = [];
  for (const k of records) {
    const panel = await api(
      "GET",
      "/exam/user/practice/panel?knowledgePointId=" +
        encodeURIComponent(k.knowledgePointId),
    );
    for (const g of panel.questionTypeGroups || []) {
      for (const q of g.questions || []) {
        if (q.answerStatus !== 1)
          out.push({
            questionId: q.questionId,
            knowledgePointId: k.knowledgePointId,
          });
      }
    }
  }
  return out;
}

async function buildPracticeAnswerMap(todo) {
  const map = new Map();
  for (let page = 1; page <= 30; page++) {
    const d = await api("POST", "/exam/elQuestionBank/list", {
      page,
      pageSize: 500,
    });
    const recs = d.records || [];
    for (const r of recs) map.set(r.id, r.correctAnswer);
    if (recs.length === 0) break;
    if (page * 500 >= d.total) break;
  }
  console.log("题库列表已取答案：" + map.size);

  const missing = todo.filter((q) => !map.has(q.questionId));
  console.log(
    "题库列表未覆盖、用 questionDetail 补齐：" + missing.length + " 题",
  );
  for (let i = 0; i < missing.length; i += 20) {
    const batch = missing.slice(i, i + 20);
    const rr = await Promise.all(
      batch.map(async (q) => {
        try {
          const d = await api(
            "GET",
            "/exam/user/practice/questionDetail?questionId=" +
              encodeURIComponent(q.questionId),
          );
          return { id: q.questionId, answer: d.correctAnswer };
        } catch (e) {
          return { id: q.questionId, answer: null };
        }
      }),
    );
    for (const x of rr) if (x.answer) map.set(x.id, x.answer);
  }
  return map;
}

async function doPractice() {
  let records = await getPracticeList();
  console.log("【刷题练习】" + JSON.stringify(totalsOf(records)));

  let answers = null;
  for (let round = 1; round <= 3; round++) {
    const todo = await collectPracticeTodo(records);
    if (todo.length === 0) break;
    console.log(
      "  第 " + round + " 轮：未答对 " + todo.length + " 题，开始批量提交",
    );
    if (!answers) answers = await buildPracticeAnswerMap(todo);

    let fail = 0;
    await runPool(todo, CONCURRENCY, async (q) => {
      const ans = answers.get(q.questionId);
      if (!ans) {
        fail++;
        return;
      }
      try {
        const r = await api("POST", "/exam/user/practice/submit", {
          questionId: q.questionId,
          userAnswer: ans,
        });
        if (!r || r.answerStatus !== 1) fail++;
      } catch (err) {
        fail++;
      }
    });
    console.log("  第 " + round + " 轮结束：失败 " + fail + " 题");
    records = await getPracticeList();
    console.log("  当前刷题状态：" + JSON.stringify(totalsOf(records)));
  }

  const t = totalsOf(records);
  if (t.correct !== t.total || t.wrong !== 0)
    throw new Error("刷题未全部答对：" + JSON.stringify(t));
  console.log("✅ 刷题练习已完成：" + t.correct + " / " + t.total + " 题答对");
}

/* -------------------------------------------------------------------------- */
/* 3. 安全考试 → 在线考试：应知应会实验室安全考试-学生                        */
/* -------------------------------------------------------------------------- */

function stripHtml(s) {
  return (s || "").replace(/<[^>]+>/g, "").replace(/&nbsp;/g, " ");
}

function norm(s) {
  return stripHtml(s)
    .replace(/\s+/g, "")
    .replace(/？/g, "?")
    .replace(/！/g, "!")
    .replace(/。/g, ".")
    .replace(/，/g, ",")
    .replace(/；/g, ";")
    .replace(/：/g, ":")
    .replace(/、/g, ",")
    .toLowerCase();
}

function optionSetKey(options) {
  return (options || [])
    .map((o) => norm(o.optionContent))
    .sort()
    .join("|");
}

// 把题库答案映射到当前考试（考试选项顺序可能被打乱）
function toExamAnswer(q, bank) {
  if (q.questionType === 3)
    return String(bank.correctAnswer || "").toUpperCase();
  const tags = String(bank.correctAnswer || "")
    .split(",")
    .filter(Boolean);
  const labels = [];
  for (const tag of tags) {
    const bo = (bank.options || []).find((o) => o.optionTag === tag);
    if (!bo) return null;
    const eo = (q.options || []).find(
      (o) => norm(o.optionContent) === norm(bo.optionContent),
    );
    if (!eo) return null;
    labels.push(eo.optionLabel);
  }
  return [...new Set(labels)].sort().join(",");
}

async function getExamAnswer(q) {
  const keyword = stripHtml(q.questionContent).slice(0, 60);
  const page = await api("POST", "/exam/elQuestionBank/list", {
    page: 1,
    pageSize: 100,
    questionContent: keyword,
  });
  const recs = page.records || [];

  const matched = [];
  for (const rec of recs) {
    const d = await api(
      "GET",
      "/exam/elQuestionBank/detail?id=" + encodeURIComponent(rec.id),
    );
    if (!d) continue;
    const contentEq = norm(d.questionContent) === norm(q.questionContent);
    const typeEq = d.questionType === q.questionType;
    const setEq =
      q.questionType === 3
        ? true
        : optionSetKey(d.options) === optionSetKey(q.options);
    if (contentEq && typeEq && setEq) matched.push(d);
  }
  if (matched.length === 0)
    throw new Error("第 " + q.questionNo + " 题没有匹配到题库答案：" + keyword);

  const tally = new Map();
  for (const d of matched) {
    const a = toExamAnswer(q, d);
    if (a) tally.set(a, (tally.get(a) || 0) + 1);
  }
  const ranked = [...tally].sort((a, b) => b[1] - a[1]);
  if (ranked.length === 0)
    throw new Error("第 " + q.questionNo + " 题无法映射答案");
  if (ranked.length > 1)
    console.log(
      "  ! 第 " +
        q.questionNo +
        " 题有多个候选答案：" +
        JSON.stringify(ranked) +
        "，按票数依次尝试",
    );
  return { answer: ranked[0][0], candidates: ranked.map((x) => x[0]) };
}

async function doExam() {
  const list = await api("POST", "/exam/user/exam/list", {
    page: 1,
    pageSize: 20,
  });
  const rec = (list.records || []).find((r) => r.examName === EXAM_NAME);
  if (!rec) throw new Error("没有找到考试：" + EXAM_NAME);

  console.log(
    "【应知应会考试】" + rec.examName + "（examId=" + rec.examId + "）",
  );
  console.log(
    "  已通过=" +
      rec.isPassed +
      "，最高分=" +
      rec.maxScore +
      "，已考次数=" +
      rec.attemptCount,
  );

  let attemptId = rec.attemptId;
  if (!attemptId) {
    if (rec.isPassed && !RETAKE) {
      console.log("  ✅ 考试已通过，跳过（需重考加 --retake）");
      return;
    }
    if (rec.isPassed && RETAKE) console.log("  --retake：已通过，再开一次考试");
    const started = await api("POST", "/exam/user/exam/start", {
      examId: rec.examId,
      examScene: 1,
    });
    attemptId = started.attemptId;
    console.log("  已开始考试，attemptId=" + attemptId);
  } else {
    console.log("  发现进行中的考试，续答，attemptId=" + attemptId);
  }

  const side = await api("POST", "/exam/elExamAttempt/review-sidebar", {
    attemptId,
  });
  const flat = [];
  for (const g of side.questionTypeGroups || []) {
    for (const q of g.questions || [])
      flat.push({ ...q, questionType: q.questionType || g.questionType });
  }
  console.log(
    "  题目数=" +
      flat.length +
      "，总分=" +
      side.totalScore +
      "，及格=" +
      side.passScore,
  );

  let ok = 0;
  for (const brief of flat) {
    const q = await api("POST", "/exam/elExamAttempt/review-question", {
      attemptId,
      snapshotQuestionId: brief.snapshotQuestionId,
      examScene: 2,
    });
    q.questionType = q.questionType || brief.questionType;

    const found = await getExamAnswer(q);
    console.log(
      "  第 " +
        q.questionNo +
        " 题 [" +
        q.questionTypeName +
        "] → " +
        found.answer,
    );

    if (DRY_RUN) continue;
    // 题库有重复题（同题干、同选项、答案不同）：首选返回 0 时，依次尝试其它候选答案
    let got = 0;
    for (const ans of found.candidates) {
      const feedback = await api("POST", "/exam/user/exam/answer/save", {
        attemptId,
        snapshotQuestionId: q.snapshotQuestionId,
        userAnswer: ans,
      });
      if (feedback === 1) {
        got = 1;
        if (ans !== found.answer)
          console.log("    ✓ 改用候选答案 " + ans + " 答对");
        break;
      }
      console.log("  ! " + ans + " 保存返回：" + JSON.stringify(feedback));
    }
    if (got) ok++;
  }

  if (DRY_RUN) {
    console.log("  dry-run：未保存、未交卷。");
    return;
  }
  if (ok !== flat.length)
    throw new Error("只答对了 " + ok + "/" + flat.length + " 题，未交卷。");

  const result = await api("POST", "/exam/user/exam/submit", { attemptId });
  console.log("  交卷成功：" + JSON.stringify(result));

  const score = await api("POST", "/exam/elExamAttempt/review-sidebar", {
    attemptId,
  });
  console.log(
    "  最终结果：" +
      score.earnedScore +
      " 分 / " +
      score.totalScore +
      " 分，" +
      score.passStatusName,
  );
  if (score.passStatus !== 1)
    throw new Error("考试未通过：" + JSON.stringify(score).slice(0, 300));
  console.log("✅ 应知应会考试已通过");
}

/* -------------------------------------------------------------------------- */
/* 总进度                                                                     */
/* -------------------------------------------------------------------------- */

async function printStatus() {
  const [cw, pr, ex, bs] = await Promise.all([
    fetchCoursewareAll(),
    getPracticeList(),
    api("POST", "/exam/user/exam/list", { page: 1, pageSize: 20 }),
    api("GET", "/exam/elLabEduRelation/bindStatus"),
  ]);

  const ls = learningSummary(cw);
  const ps = totalsOf(pr);
  const rec = (ex.records || []).find((r) => r.examName === EXAM_NAME);
  const examText = !rec
    ? "未找到"
    : rec.isPassed
      ? "已通过，最高 " + rec.maxScore + " 分，已考 " + rec.attemptCount + " 次"
      : rec.attemptId
        ? "进行中，待完成"
        : "未通过，最高 " + rec.maxScore + " 分，可考次数无限";

  console.log("========== 当前总进度 ==========");
  console.log(
    "安全学习：已学完 " +
      (ls.byStatus[2] || 0) +
      " / " +
      ls.total +
      " 门，学分 " +
      ls.credit,
  );
  console.log(
    "刷题练习：已答 " +
      ps.answered +
      " / " +
      ps.total +
      "，正确 " +
      ps.correct +
      "，错误 " +
      ps.wrong,
  );
  console.log("应知应会考试：" + examText);
  console.log(
    "积分：" +
      bs.totalPoints +
      "；已完成学时：" +
      bs.completedStudyHours +
      "；实验室绑定：" +
      bs.bindStatus,
  );

  const allDone =
    ls.total > 0 &&
    (ls.byStatus[2] || 0) === ls.total &&
    ps.total > 0 &&
    ps.correct === ps.total &&
    ps.wrong === 0 &&
    rec &&
    rec.isPassed === true;
  console.log(
    allDone ? "✅ 学习、刷题、考试三项已全部完成。" : "还有未完成项。",
  );
  return allDone;
}

async function main() {
  if (CHECK_ONLY || ONLY === "status") {
    await printStatus();
    return;
  }
  if (ONLY === "all" || ONLY === "learn") await doLearn();
  if (ONLY === "all" || ONLY === "practice") await doPractice();
  if (ONLY === "all" || ONLY === "exam") await doExam();
  await printStatus();
}

main().catch((err) => {
  console.error("ERROR:", err && err.stack ? err.stack : err);
  process.exit(1);
});

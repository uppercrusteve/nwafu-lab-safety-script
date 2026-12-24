#!/usr/bin/env node
"use strict";

/**
 * 西北农林科技大学 实验室安全教育与考试系统
 * “应知应会实验室安全考试-学生”自动答题脚本
 *
 * 用法（PowerShell）：
 *   $env:LAB_TOKEN = '登录后浏览器里 System-Platform-Token 的值'
 *   node lab_exam_auto.js                       # 查看当前考试状态
 *   node lab_exam_auto.js --start               # 开始考试并自动答题、交卷
 *   node lab_exam_auto.js                       # 如果考试已开始（有 attemptId），自动续答
 *   node lab_exam_auto.js --start --dry-run     # 只打印答案，不保存、不交卷
 *
 * 说明：答题逻辑是先把每道考试题在题库里做精确匹配（题干、题型、选项集合都一致），
 *       再取题库里的 correctAnswer，并按选项文字映射回本次考试打乱后的选项字母。
 */

const API_BASE = "https://labcontrol.nwafu.edu.cn/api";
const TARGET_NAME = "应知应会实验室安全考试-学生";

const args = process.argv.slice(2);
const hasFlag = (name) => args.includes(name);
const tokenArg = args.find((a) => a.startsWith("--token="));
const TOKEN =
  (tokenArg ? tokenArg.slice(8) : "") || process.env.LAB_TOKEN || "";

if (!TOKEN) {
  console.error(
    "缺少 LAB_TOKEN。请把登录后的 System-Platform-Token 放进环境变量 LAB_TOKEN。",
  );
  console.error(
    "PowerShell: $env:LAB_TOKEN='粘贴token'; node lab_exam_auto.js --start",
  );
  process.exit(1);
}

const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

async function api(method, path, body, tries = 3) {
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
      if (i < tries - 1) await sleep(800);
    }
  }
  throw lastErr;
}

function stripHtml(s) {
  return (s || "").replace(/<[^>]+>/g, "").replace(/&nbsp;/g, " ");
}

// 与原手写运行代码相同的比较口径：去空白，把中文标点归一成英文标点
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

function optionSetKey(options, labelKey) {
  return (options || [])
    .map((o) => norm(o.optionContent))
    .sort()
    .join("|");
}

// 把题库答案映射到当前考试（选项顺序可能被打乱）
function toExamAnswer(q, bank) {
  if (q.questionType === 3) {
    // 判断题：题库和考试都用 Y / N；考试选项文案是“对 / 错”
    return String(bank.correctAnswer || "").toUpperCase();
  }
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

async function getAnswer(q) {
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
    // 判断题题库的选项文案是“正确/错误”，考试是“对/错”，所以判断题不比文案
    const setEq =
      q.questionType === 3
        ? true
        : optionSetKey(d.options) === optionSetKey(q.options);

    if (contentEq && typeEq && setEq) matched.push(d);
  }

  if (matched.length === 0) {
    throw new Error("第 " + q.questionNo + " 题没有匹配到题库答案：" + keyword);
  }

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
        "，取票数最高",
    );
  return {
    answer: ranked[0][0],
    candidateCount: matched.length,
    tally: ranked,
  };
}

async function main() {
  const list = await api("POST", "/exam/user/exam/list", {
    page: 1,
    pageSize: 20,
  });
  const rec = (list.records || []).find((r) => r.examName === TARGET_NAME);
  if (!rec) throw new Error("没有找到考试：" + TARGET_NAME);

  console.log("考试：" + rec.examName + "（examId=" + rec.examId + "）");
  console.log(
    "已通过：" +
      rec.isPassed +
      "，最高分：" +
      rec.maxScore +
      "，已考试次数：" +
      rec.attemptCount,
  );

  let attemptId = rec.attemptId;
  if (!attemptId) {
    if (!hasFlag("--start")) {
      console.log(
        "当前没有进行中的考试。加 --start 开始考试（该考试可考试次数：无限次）。",
      );
      return;
    }
    const started = await api("POST", "/exam/user/exam/start", {
      examId: rec.examId,
      examScene: 1,
    });
    attemptId = started.attemptId;
    console.log("已开始考试，attemptId=" + attemptId);
  } else {
    console.log("续答已有考试，attemptId=" + attemptId);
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
    "题目数：" +
      flat.length +
      "，总分：" +
      side.totalScore +
      "，及格：" +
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

    const { answer } = await getAnswer(q);
    console.log(
      "第 " + q.questionNo + " 题 [" + q.questionTypeName + "] → " + answer,
    );

    if (hasFlag("--dry-run")) continue;

    // 保存答案，接口返回 1 表示答对、0 表示答错
    const feedback = await api("POST", "/exam/user/exam/answer/save", {
      attemptId,
      snapshotQuestionId: q.snapshotQuestionId,
      userAnswer: answer,
    });
    if (feedback === 1) ok++;
    else console.log("  ! 保存返回：" + JSON.stringify(feedback));
  }

  if (hasFlag("--dry-run")) {
    console.log("dry-run 完成，未保存、未交卷。");
    return;
  }
  if (ok !== flat.length)
    throw new Error("只答对了 " + ok + "/" + flat.length + " 题，未交卷。");

  const result = await api("POST", "/exam/user/exam/submit", { attemptId });
  console.log("交卷成功：" + JSON.stringify(result));

  const score = await api("POST", "/exam/elExamAttempt/review-sidebar", {
    attemptId,
  });
  console.log(
    "最终结果：" +
      score.earnedScore +
      " 分 / " +
      score.totalScore +
      " 分，" +
      score.passStatusName,
  );
}

main().catch((err) => {
  console.error("ERROR:", err && err.stack ? err.stack : err);
  process.exit(1);
});

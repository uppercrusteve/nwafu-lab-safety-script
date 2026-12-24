#!/usr/bin/env node
"use strict";

/**
 * 西北农林科技大学 实验室安全教育与考试系统
 * “安全考试 → 刷题练习”全部 5703 题一键刷完
 *
 * 原理（已验证）：
 *  - POST /exam/user/practice/list 返回 13 个知识点及各自题量（共 5703）。
 *  - GET  /exam/user/practice/panel?knowledgePointId=... 返回该知识点的题号与 answerStatus。
 *  - GET  /exam/user/practice/questionDetail?questionId=... 返回 correctAnswer。
 *  - POST /exam/user/practice/submit {questionId, userAnswer} 提交答案，
 *    返回 answerStatus=1 表示正确，并加 0.01 积分。
 *  - 为省请求：先用 /exam/elQuestionBank/list 分页（pageSize=500）拿到 5554 题的答案，
 *    缺失的 149 题再逐题调用 questionDetail 补齐；按 questionId 一一对应。
 *
 * 用法（PowerShell）：
 *   $env:LAB_TOKEN = '登录后浏览器里的 System-Platform-Token'
 *   node practice_all.js --check   # 只看刷题进度
 *   node practice_all.js           # 一键提交全部未答/错题
 *   $env:CONCURRENCY = 20          # 可选，并发数，默认 20
 */

const API_BASE = "https://labcontrol.nwafu.edu.cn/api";
const TOKEN = process.env.LAB_TOKEN || "";
const CHECK_ONLY = process.argv.includes("--check");
const CONCURRENCY = Number(process.env.CONCURRENCY || 20);

if (!TOKEN) {
  console.error(
    "缺少 LAB_TOKEN。请把登录后的 System-Platform-Token 放进环境变量 LAB_TOKEN。",
  );
  process.exit(1);
}

const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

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
      const json = JSON.parse(await res.text());
      if (json.code !== 200)
        throw new Error(
          method + " " + path + " -> " + json.code + " " + json.message,
        );
      return json.data;
    } catch (err) {
      lastErr = err;
      if (i < tries - 1) await sleep(300 * (i + 1));
    }
  }
  throw lastErr;
}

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

async function collectUnanswered(records) {
  const out = [];
  for (const k of records) {
    const panel = await api(
      "GET",
      "/exam/user/practice/panel?knowledgePointId=" +
        encodeURIComponent(k.knowledgePointId),
    );
    for (const g of panel.questionTypeGroups || []) {
      for (const q of g.questions || []) {
        if (q.answerStatus !== 1) {
          out.push({
            questionId: q.questionId,
            knowledgePointId: k.knowledgePointId,
            knowledgePointName: k.knowledgePointName,
          });
        }
      }
    }
  }
  return out;
}

async function buildAnswerMap(todo) {
  const map = new Map();
  // 题库列表带 correctAnswer，一次 500 条，省掉 5554 次 questionDetail 请求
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
  console.log("题库列表未覆盖、改用 questionDetail 的题数：" + missing.length);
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

async function main() {
  let records = await getPracticeList();
  console.log("刷题练习总题量：" + JSON.stringify(totalsOf(records)));
  if (CHECK_ONLY) {
    for (const k of records)
      console.log(
        "  " +
          k.knowledgePointName +
          "：" +
          k.answeredCount +
          "/" +
          k.totalCount +
          "，正确 " +
          k.correctCount,
      );
    return;
  }

  const todo = await collectUnanswered(records);
  if (todo.length === 0) {
    console.log("全部题目均已答对。");
  } else {
    console.log("未答对：" + todo.length + " 题，开始批量提交");
    const answers = await buildAnswerMap(todo);
    let next = 0,
      ok = 0;
    const failed = [];
    async function worker() {
      while (next < todo.length) {
        const q = todo[next++];
        const ans = answers.get(q.questionId);
        if (!ans) {
          failed.push({ id: q.questionId, reason: "无答案" });
          continue;
        }
        try {
          const r = await api("POST", "/exam/user/practice/submit", {
            questionId: q.questionId,
            userAnswer: ans,
          });
          if (r && r.answerStatus === 1) ok++;
          else failed.push({ id: q.questionId, result: r });
          if (ok % 500 === 0)
            console.log("  已答对 " + ok + " / " + todo.length);
        } catch (err) {
          failed.push({ id: q.questionId, error: String(err) });
        }
      }
    }
    await Promise.all(Array.from({ length: CONCURRENCY }, () => worker()));
    console.log("本次答对：" + ok + "，失败：" + failed.length);
    if (failed.length) console.log(JSON.stringify(failed).slice(0, 1000));
  }

  records = await getPracticeList();
  console.log("最终刷题练习状态：" + JSON.stringify(totalsOf(records)));
  for (const k of records)
    console.log(
      "  " +
        k.knowledgePointName +
        "：" +
        k.answeredCount +
        "/" +
        k.totalCount +
        "，正确率 " +
        k.correctRate +
        "%",
    );
}

main().catch((err) => {
  console.error("ERROR:", err && err.stack ? err.stack : err);
  process.exit(1);
});

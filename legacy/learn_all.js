#!/usr/bin/env node
"use strict";

/**
 * 西北农林科技大学 实验室安全教育与考试系统
 * “安全学习 → 知识学习”全部课件一键学完
 *
 * 原理（已验证）：
 *  - 每门课件有 minLearningDuration（最低学习时长，秒）。
 *  - POST /exam/user/courseware/learning/reportProgress 每次最多累计 120 秒
 *    （duration > 120 会被后台截到 120）。
 *  - learnedDuration 达到 minLearningDuration 的 80% 后，
 *    POST /exam/user/courseware/learning/confirmCompletion 即可成功。
 *  - 成功后 learnStatus 变成 2（已学完），并累计 creditHours 与积分。
 *
 * 用法（PowerShell）：
 *   $env:LAB_TOKEN = '登录后浏览器里的 System-Platform-Token'
 *   node learn_all.js             # 一键补完所有未学完的课件
 *   node learn_all.js --check     # 只看进度，不做修改
 *   $env:CONCURRENCY = 10         # 可选，并发数，默认 10
 */

const API_BASE = "https://labcontrol.nwafu.edu.cn/api";
const TOKEN = process.env.LAB_TOKEN || "";
const CHECK_ONLY = process.argv.includes("--check");
const CONCURRENCY = Number(process.env.CONCURRENCY || 10);
const MIN_RATIO = 0.8;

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
      if (i < tries - 1) await sleep(500 * (i + 1));
    }
  }
  throw lastErr;
}

async function fetchAll() {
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

function summarize(all) {
  const byStatus = {};
  let credit = 0;
  for (const c of all) {
    byStatus[c.learnStatus] = (byStatus[c.learnStatus] || 0) + 1;
    credit += Number(c.creditHours || 0);
  }
  return { total: all.length, byStatus, credit: Number(credit.toFixed(2)) };
}

async function doCourse(c) {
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

async function main() {
  let all = await fetchAll();
  console.log(
    "课件总数：" + all.length + "，状态统计：" + JSON.stringify(summarize(all)),
  );

  if (CHECK_ONLY) return;

  const todo = all.filter((c) => c.learnStatus !== 2);
  if (todo.length === 0) {
    console.log("全部课件已学完。");
  } else {
    console.log(
      "剩余未学完：" +
        todo.length +
        " 门，开始批量学习（并发 " +
        CONCURRENCY +
        "）...",
    );
    let next = 0;
    let ok = 0;
    const failed = [];
    async function worker() {
      while (next < todo.length) {
        const c = todo[next++];
        try {
          await doCourse(c);
          ok++;
          if (ok % 20 === 0)
            console.log("  已学完 " + ok + " / " + todo.length);
        } catch (err) {
          failed.push({
            coursewareId: c.coursewareId,
            name: c.coursewareName,
            error: String(err),
          });
        }
      }
    }
    await Promise.all(Array.from({ length: CONCURRENCY }, () => worker()));
    console.log("本次完成：" + ok + "，失败：" + failed.length);
    if (failed.length) console.log(JSON.stringify(failed).slice(0, 1000));
  }

  all = await fetchAll();
  console.log("最终状态：" + JSON.stringify(summarize(all)));
  try {
    const bs = await api("GET", "/exam/elLabEduRelation/bindStatus");
    console.log(
      "completedStudyHours=" +
        bs.completedStudyHours +
        "，totalPoints=" +
        bs.totalPoints +
        "，bindStatus=" +
        bs.bindStatus,
    );
  } catch (e) {
    console.log("bindStatus 读取失败：" + e.message);
  }
}

main().catch((err) => {
  console.error("ERROR:", err && err.stack ? err.stack : err);
  process.exit(1);
});

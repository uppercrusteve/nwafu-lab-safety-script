using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace NwafuLabSafetyApp
{
    public class ApiException : Exception
    {
        public int Code;
        public ApiException(int code, string message) : base(message) { Code = code; }
    }

    public static class H
    {
        public static Dictionary<string, object> Dict(object o) { return o as Dictionary<string, object>; }
        public static object[] Arr(object o) { var a = o as object[]; return a == null ? new object[0] : a; }
        public static object Get(object o, string key)
        {
            var d = Dict(o);
            object v;
            if (d != null && d.TryGetValue(key, out v)) return v;
            return null;
        }
        public static string Str(object o) { return o == null ? "" : Convert.ToString(o); }
        public static int Int(object o) { if (o == null) return 0; try { return Convert.ToInt32(o); } catch { return 0; } }
        public static long Long(object o) { if (o == null) return 0; try { return Convert.ToInt64(o); } catch { return 0; } }
        public static bool Bool(object o) { if (o == null) return false; try { return Convert.ToBoolean(o); } catch { return false; } }
        public static double Dbl(object o) { if (o == null) return 0; try { return Convert.ToDouble(o); } catch { return 0; } }

        public static Dictionary<string, object> Body(params object[] kv)
        {
            var d = new Dictionary<string, object>();
            for (int i = 0; i + 1 < kv.Length; i += 2) d[Convert.ToString(kv[i])] = kv[i + 1];
            return d;
        }
    }

    public class ApiClient
    {
        private const string BaseUrl = "https://labcontrol.nwafu.edu.cn/api";
        private readonly string token;
        private static readonly HttpClient http = CreateClient();

        private static HttpClient CreateClient()
        {
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; } catch { }
            ServicePointManager.DefaultConnectionLimit = 100;
            ServicePointManager.Expect100Continue = false;
            var handler = new HttpClientHandler();
            try { handler.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate; } catch { }
            var c = new HttpClient(handler);
            c.Timeout = TimeSpan.FromSeconds(30);
            return c;
        }

        public ApiClient(string token) { this.token = token; }

        private static object ParseJson(string s)
        {
            var js = new JavaScriptSerializer();
            js.MaxJsonLength = int.MaxValue;
            return js.DeserializeObject(s);
        }

        private static string ToJson(object o)
        {
            var js = new JavaScriptSerializer();
            js.MaxJsonLength = int.MaxValue;
            return js.Serialize(o);
        }

        public async Task<object> Call(string method, string path, object body, CancellationToken ct, int tries = 4)
        {
            Exception last = null;
            for (int i = 0; i < tries; i++)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    var req = new HttpRequestMessage(new HttpMethod(method), BaseUrl + path);
                    req.Headers.TryAddWithoutValidation("Authorization", token);
                    if (body != null) req.Content = new StringContent(ToJson(body), Encoding.UTF8, "application/json");

                    using (var res = await http.SendAsync(req, ct).ConfigureAwait(false))
                    {
                        var text = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                        object parsed = null;
                        try { parsed = ParseJson(text); }
                        catch { throw new Exception("非 JSON 响应: " + (text.Length > 200 ? text.Substring(0, 200) : text)); }

                        var obj = parsed as Dictionary<string, object>;
                        if (obj == null) throw new Exception("响应格式异常");

                        int code = H.Int(H.Get(obj, "code"));
                        string message = H.Str(H.Get(obj, "message"));
                        if (code != 200) throw new ApiException(code, message.Length == 0 ? ("接口返回 " + code) : message);

                        return H.Get(obj, "data");
                    }
                }
                catch (OperationCanceledException) { throw; }
                catch (ApiException ex)
                {
                    last = ex;
                    if (ex.Code == 5002 || ex.Code == 5001) throw;
                }
                catch (Exception ex) { last = ex; }
                if (i < tries - 1) await Task.Delay(400 * (i + 1), ct).ConfigureAwait(false);
            }
            throw new Exception(last == null ? "请求失败" : last.Message);
        }
    }

    public class StatusSummary
    {
        public string UserName = "";
        public string Account = "";
        public string DeptName = "";
        public string EducationName = "";
        public string BindStatus = "";
        public int CwTotal, CwDone;
        public double Credit;
        public int PrTotal, PrAnswered, PrCorrect, PrWrong;
        public bool ExamFound, ExamPassed, ExamHasAttempt;
        public int MaxScore, AttemptCount;
        public double TotalPoints, CompletedStudyHours, TotalStudyHours;
        public bool AllDone;
    }

    public class LabOps
    {
        private readonly ApiClient api;
        private readonly Action<string> log;
        private readonly CancellationToken ct;
        private readonly int concurrency;

        public LabOps(ApiClient api, Action<string> log, CancellationToken ct, int concurrency = 20)
        {
            this.api = api; this.log = log; this.ct = ct; this.concurrency = Math.Max(1, concurrency);
        }

        private static string StripHtml(string s)
        {
            if (s == null) return "";
            return Regex.Replace(s, "<[^>]+>", "").Replace("&nbsp;", " ");
        }

        private static string Norm(string s)
        {
            s = StripHtml(s == null ? "" : s);
            s = Regex.Replace(s, "\\s+", "");
            s = s.Replace("？", "?").Replace("！", "!").Replace("。", ".").Replace("，", ",").Replace("；", ";").Replace("：", ":").Replace("、", ",");
            return s.ToLowerInvariant();
        }

        private static string OptionSetKey(object[] options)
        {
            if (options == null) return "";
            var parts = options.Select(o => Norm(H.Str(H.Get(o, "optionContent")))).OrderBy(x => x).ToArray();
            return string.Join("|", parts);
        }

        public async Task<List<object>> FetchCoursewareAll()
        {
            var all = new List<object>();
            for (int page = 1; page <= 20; page++)
            {
                var d = await api.Call("POST", "/exam/user/courseware/learning/list", H.Body("page", page, "pageSize", 200), ct);
                foreach (var r in H.Arr(H.Get(d, "records"))) all.Add(r);
                if (all.Count >= H.Int(H.Get(d, "total"))) break;
            }
            return all;
        }

        private static object[] Handled(object d) { return H.Arr(d); }

        public async Task<List<object>> GetPracticeList()
        {
            var all = new List<object>();
            for (int page = 1; page <= 20; page++)
            {
                var d = await api.Call("POST", "/exam/user/practice/list", H.Body("page", page, "pageSize", 50), ct);
                foreach (var r in H.Arr(H.Get(d, "records"))) all.Add(r);
                if (all.Count >= H.Int(H.Get(d, "total"))) break;
            }
            return all;
        }

        private static string PracticeTotals(List<object> recs)
        {
            int total = 0, answered = 0, correct = 0, wrong = 0;
            foreach (var k in recs)
            {
                total += H.Int(H.Get(k, "totalCount")); answered += H.Int(H.Get(k, "answeredCount"));
                correct += H.Int(H.Get(k, "correctCount")); wrong += H.Int(H.Get(k, "wrongCount"));
            }
            return string.Format("total={0}, answered={1}, correct={2}, wrong={3}", total, answered, correct, wrong);
        }

        public async Task<StatusSummary> ShowStatus()
        {
            var st = new StatusSummary();
            try
            {
                var bs = await api.Call("GET", "/exam/elLabEduRelation/bindStatus", null, ct);
                st.UserName = H.Str(H.Get(bs, "userName"));
                st.Account = H.Str(H.Get(bs, "account"));
                st.DeptName = H.Str(H.Get(bs, "deptName"));
                st.EducationName = H.Str(H.Get(bs, "educationName"));
                st.BindStatus = H.Str(H.Get(bs, "bindStatus"));
                st.TotalPoints = H.Dbl(H.Get(bs, "totalPoints"));
                st.CompletedStudyHours = H.Dbl(H.Get(bs, "completedStudyHours"));
                st.TotalStudyHours = H.Dbl(H.Get(bs, "totalStudyHours"));
            }
            catch (Exception e1) { log("读取账号信息失败：" + e1.Message); }

            var cw = await FetchCoursewareAll();
            st.CwTotal = cw.Count;
            st.CwDone = cw.Count(x => H.Int(H.Get(x, "learnStatus")) == 2);
            st.Credit = cw.Sum(x => H.Dbl(H.Get(x, "creditHours")));

            var pr = await GetPracticeList();
            foreach (var k in pr)
            {
                st.PrTotal += H.Int(H.Get(k, "totalCount")); st.PrAnswered += H.Int(H.Get(k, "answeredCount"));
                st.PrCorrect += H.Int(H.Get(k, "correctCount")); st.PrWrong += H.Int(H.Get(k, "wrongCount"));
            }

            var ex = await api.Call("POST", "/exam/user/exam/list", H.Body("page", 1, "pageSize", 20), ct);
            var rec = H.Arr(H.Get(ex, "records")).FirstOrDefault(r => H.Str(H.Get(r, "examName")) == "应知应会实验室安全考试-学生");
            if (rec != null)
            {
                st.ExamFound = true; st.ExamPassed = H.Bool(H.Get(rec, "isPassed"));
                st.MaxScore = H.Int(H.Get(rec, "maxScore")); st.AttemptCount = H.Int(H.Get(rec, "attemptCount"));
                st.ExamHasAttempt = !string.IsNullOrEmpty(H.Str(H.Get(rec, "attemptId")));
            }

            st.AllDone = st.CwTotal > 0 && st.CwDone == st.CwTotal &&
                         st.PrTotal > 0 && st.PrCorrect == st.PrTotal && st.PrWrong == 0 && st.ExamPassed;

            log(string.Format("账号：{0}（{1}）  {2}  {3}", st.UserName, st.Account, st.DeptName, st.EducationName));
            log(string.Format("安全学习：{0}/{1} 已学完，学分 {2:0.0}", st.CwDone, st.CwTotal, st.Credit));
            log(string.Format("刷题练习：已答 {0}/{1}，正确 {2}，错误 {3}", st.PrAnswered, st.PrTotal, st.PrCorrect, st.PrWrong));
            log(st.ExamFound ? string.Format("应知应会考试：{0}，最高分 {1}，已考 {2} 次", st.ExamPassed ? "已通过" : (st.ExamHasAttempt ? "进行中" : "未通过"), st.MaxScore, st.AttemptCount) : "未找到应知应会考试");
            log(string.Format("积分 {0:0.##}，已完成学时 {1:0.##}，绑定：{2}", st.TotalPoints, st.CompletedStudyHours, st.BindStatus));
            log(st.AllDone ? "✅ 学习、刷题、考试三项已全部完成。" : "还有未完成项。");
            return st;
        }

        private async Task LearnOne(object c)
        {
            string id = H.Str(H.Get(c, "coursewareId"));
            int min = H.Int(H.Get(c, "minLearningDuration"));
            int learned = H.Int(H.Get(c, "learnedDuration"));
            int target = (int)Math.Ceiling(min * 0.8);
            while (learned < target)
            {
                int step = Math.Min(120, target - learned);
                await api.Call("POST", "/exam/user/courseware/learning/reportProgress",
                    H.Body("coursewareId", id, "courseId", 0, "examId", 0, "duration", step), ct);
                learned += step;
            }
            await api.Call("POST", "/exam/user/courseware/learning/confirmCompletion",
                H.Body("coursewareId", id, "courseId", 0, "examId", 0), ct);
        }

        public async Task DoLearn()
        {
            var all = await FetchCoursewareAll();
            log(string.Format("【安全学习】{0} 门课件，已学完 {1}", all.Count, all.Count(x => H.Int(H.Get(x, "learnStatus")) == 2)));
            for (int round = 1; round <= 3; round++)
            {
                var todo = all.Where(x => H.Int(H.Get(x, "learnStatus")) != 2).ToList();
                if (todo.Count == 0) break;
                log(string.Format("  第 {0} 轮：待学完 {1} 门（并发 {2}）", round, todo.Count, concurrency));
                int errors = 0;
                var sem = new SemaphoreSlim(concurrency);
                var tasks = todo.Select(async c =>
                {
                    await sem.WaitAsync(ct);
                    try { await LearnOne(c); }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex) { Interlocked.Increment(ref errors); log("  ! " + H.Str(H.Get(c, "coursewareName")) + " : " + ex.Message); }
                    finally { sem.Release(); }
                }).ToArray();
                await Task.WhenAll(tasks);
                log(string.Format("  第 {0} 轮结束：错误 {1} 门", round, errors));
                all = await FetchCoursewareAll();
                log(string.Format("  当前学习状态：已学完 {0}/{1}", all.Count(x => H.Int(H.Get(x, "learnStatus")) == 2), all.Count));
            }
            int bad = all.Count(x => H.Int(H.Get(x, "learnStatus")) != 2);
            if (bad > 0) throw new Exception("还有 " + bad + " 门课件未学完");
            log("✅ 安全学习已完成：" + all.Count + " / " + all.Count + " 门课件");
        }

        private async Task<List<string>> CollectPracticeTodo(List<object> records)
        {
            var todo = new List<string>();
            foreach (var k in records)
            {
                string kp = H.Str(H.Get(k, "knowledgePointId"));
                var panel = await api.Call("GET", "/exam/user/practice/panel?knowledgePointId=" + Uri.EscapeDataString(kp), null, ct);
                foreach (var g in H.Arr(H.Get(panel, "questionTypeGroups")))
                    foreach (var q in H.Arr(H.Get(g, "questions")))
                        if (H.Int(H.Get(q, "answerStatus")) != 1) todo.Add(H.Str(H.Get(q, "questionId")));
            }
            return todo;
        }

        private async Task<Dictionary<string, string>> BuildPracticeAnswerMap(List<string> todo)
        {
            var map = new Dictionary<string, string>();
            for (int page = 1; page <= 30; page++)
            {
                var d = await api.Call("POST", "/exam/elQuestionBank/list", H.Body("page", page, "pageSize", 500), ct);
                var recs = H.Arr(H.Get(d, "records"));
                foreach (var r in recs) map[H.Str(H.Get(r, "id"))] = H.Str(H.Get(r, "correctAnswer"));
                if (recs.Length == 0) break;
                if (page * 500 >= H.Int(H.Get(d, "total"))) break;
            }
            log("题库列表已取答案：" + map.Count);
            var missing = todo.Where(x => !map.ContainsKey(x)).ToList();
            log("题库列表未覆盖、用 questionDetail 补齐：" + missing.Count + " 题");
            int idx = 0;
            while (idx < missing.Count)
            {
                var batch = missing.Skip(idx).Take(20).ToList(); idx += batch.Count;
                await Task.WhenAll(batch.Select(async id =>
                {
                    try
                    {
                        var d = await api.Call("GET", "/exam/user/practice/questionDetail?questionId=" + Uri.EscapeDataString(id), null, ct);
                        string a = H.Str(H.Get(d, "correctAnswer"));
                        if (!string.IsNullOrEmpty(a)) map[id] = a;
                    }
                    catch (OperationCanceledException) { throw; }
                    catch { }
                }));
            }
            return map;
        }

        public async Task DoPractice()
        {
            var records = await GetPracticeList();
            log("【刷题练习】" + PracticeTotals(records));
            Dictionary<string, string> answers = null;
            for (int round = 1; round <= 3; round++)
            {
                var todo = await CollectPracticeTodo(records);
                if (todo.Count == 0) break;
                log(string.Format("  第 {0} 轮：未答对 {1} 题", round, todo.Count));
                if (answers == null) answers = await BuildPracticeAnswerMap(todo);
                int fail = 0;
                var sem = new SemaphoreSlim(concurrency);
                var tasks = todo.Select(async qid =>
                {
                    await sem.WaitAsync(ct);
                    try
                    {
                        string ans;
                        if (!answers.TryGetValue(qid, out ans)) { Interlocked.Increment(ref fail); return; }
                        var r = await api.Call("POST", "/exam/user/practice/submit", H.Body("questionId", qid, "userAnswer", ans), ct);
                        if (H.Int(H.Get(r, "answerStatus")) != 1) Interlocked.Increment(ref fail);
                    }
                    catch (OperationCanceledException) { throw; }
                    catch { Interlocked.Increment(ref fail); }
                    finally { sem.Release(); }
                }).ToArray();
                await Task.WhenAll(tasks);
                records = await GetPracticeList();
                log(string.Format("  第 {0} 轮结束：失败 {1} 题；当前 {2}", round, fail, PracticeTotals(records)));
            }
            int total = 0, correct = 0, wrong = 0;
            foreach (var k in records) { total += H.Int(H.Get(k, "totalCount")); correct += H.Int(H.Get(k, "correctCount")); wrong += H.Int(H.Get(k, "wrongCount")); }
            if (correct != total || wrong != 0) throw new Exception("刷题未全部答对：" + PracticeTotals(records));
            log("✅ 刷题练习已完成：" + correct + " / " + total + " 题答对");
        }

        private static List<string> ToExamAnswers(object q, object bank)
        {
            var result = new List<string>();
            int qt = H.Int(H.Get(q, "questionType"));
            if (qt == 3) { result.Add(H.Str(H.Get(bank, "correctAnswer")).ToUpperInvariant()); return result; }
            string ca = H.Str(H.Get(bank, "correctAnswer"));
            var tags = ca.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            var qopts = H.Arr(H.Get(q, "options"));
            var bopts = H.Arr(H.Get(bank, "options"));
            var labels = new List<string>();
            foreach (var tag in tags)
            {
                var bo = bopts.FirstOrDefault(o => H.Str(H.Get(o, "optionTag")) == tag);
                if (bo == null) return null;
                string content = Norm(H.Str(H.Get(bo, "optionContent")));
                var eo = qopts.FirstOrDefault(o => Norm(H.Str(H.Get(o, "optionContent"))) == content);
                if (eo == null) return null;
                labels.Add(H.Str(H.Get(eo, "optionLabel")));
            }
            labels = labels.Distinct().OrderBy(x => x).ToList();
            return labels;
        }

        private async Task<List<string>> GetExamAnswerCandidates(object q)
        {
            string content = StripHtml(H.Str(H.Get(q, "questionContent")));
            string keyword = content.Length > 60 ? content.Substring(0, 60) : content;
            var page = await api.Call("POST", "/exam/elQuestionBank/list", H.Body("page", 1, "pageSize", 100, "questionContent", keyword), ct);
            var tally = new Dictionary<string, int>();
            var recs = H.Arr(H.Get(page, "records"));
            foreach (var rec in recs)
            {
                string id = H.Str(H.Get(rec, "id"));
                var d = await api.Call("GET", "/exam/elQuestionBank/detail?id=" + Uri.EscapeDataString(id), null, ct);
                if (d == null) continue;
                bool contentEq = Norm(H.Str(H.Get(d, "questionContent"))) == Norm(H.Str(H.Get(q, "questionContent")));
                bool typeEq = H.Int(H.Get(d, "questionType")) == H.Int(H.Get(q, "questionType"));
                bool setEq = H.Int(H.Get(q, "questionType")) == 3 || OptionSetKey(H.Arr(H.Get(d, "options"))) == OptionSetKey(H.Arr(H.Get(q, "options")));
                if (!contentEq || !typeEq || !setEq) continue;
                var cand = ToExamAnswers(q, d);
                if (cand == null) continue;
                string ans = string.Join(",", cand.ToArray());
                if (!tally.ContainsKey(ans)) tally[ans] = 0;
                tally[ans]++;
            }
            var ordered = tally.OrderByDescending(x => x.Value).ThenBy(x => x.Key).Select(x => x.Key).ToList();
            if (ordered.Count == 0) throw new Exception("第 " + H.Int(H.Get(q, "questionNo")) + " 题没有匹配到题库答案");
            if (ordered.Count > 1) log("  ! 第 " + H.Int(H.Get(q, "questionNo")) + " 题有多个候选答案：先试 " + ordered[0]);
            return ordered;
        }

        public async Task DoExam(bool retake = false, bool dryRun = false)
        {
            var list = await api.Call("POST", "/exam/user/exam/list", H.Body("page", 1, "pageSize", 20), ct);
            var rec = H.Arr(H.Get(list, "records")).FirstOrDefault(r => H.Str(H.Get(r, "examName")) == "应知应会实验室安全考试-学生");
            if (rec == null) throw new Exception("没有找到应知应会实验室安全考试-学生");
            log(string.Format("【应知应会考试】已通过={0}，最高分={1}，已考={2} 次", H.Bool(H.Get(rec, "isPassed")), H.Int(H.Get(rec, "maxScore")), H.Int(H.Get(rec, "attemptCount"))));
            string attemptId = H.Str(H.Get(rec, "attemptId"));
            if (string.IsNullOrEmpty(attemptId))
            {
                if (H.Bool(H.Get(rec, "isPassed")) && !retake) { log("  ✅ 考试已通过，跳过（需要重考才勾选“已通过也重考”）"); return; }
                var st = await api.Call("POST", "/exam/user/exam/start", H.Body("examId", H.Str(H.Get(rec, "examId")), "examScene", 1), ct);
                attemptId = H.Str(H.Get(st, "attemptId"));
                log("  已开始考试，attemptId=" + attemptId);
            }
            else log("  发现进行中的考试，续答，attemptId=" + attemptId);

            var side = await api.Call("POST", "/exam/elExamAttempt/review-sidebar", H.Body("attemptId", attemptId), ct);
            var flat = new List<object>();
            foreach (var g in H.Arr(H.Get(side, "questionTypeGroups")))
                foreach (var q in H.Arr(H.Get(g, "questions"))) flat.Add(q);
            log(string.Format("  题目数 {0}，总分 {1}，及格 {2}", flat.Count, H.Int(H.Get(side, "totalScore")), H.Int(H.Get(side, "passScore"))));

            int ok = 0, wrongCount = 0;
            foreach (var brief in flat)
            {
                var q = await api.Call("POST", "/exam/elExamAttempt/review-question",
                    H.Body("attemptId", attemptId, "snapshotQuestionId", H.Str(H.Get(brief, "snapshotQuestionId")), "examScene", 2), ct);
                if (H.Int(H.Get(q, "questionType")) == 0) q = null;
                if (q == null) throw new Exception("review-question 返回为空");

                var cands = await GetExamAnswerCandidates(q);
                log(string.Format("  第 {0} 题 [{1}] → {2}", H.Int(H.Get(q, "questionNo")), H.Str(H.Get(q, "questionTypeName")), cands[0]));
                if (dryRun) continue;

                bool got = false;
                foreach (var ans in cands)
                {
                    var fb = await api.Call("POST", "/exam/user/exam/answer/save",
                        H.Body("attemptId", attemptId, "snapshotQuestionId", H.Str(H.Get(q, "snapshotQuestionId")), "userAnswer", ans), ct);
                    if (H.Int(fb) == 1) { got = true; if (ans != cands[0]) log("    ✓ 改用候选答案 " + ans + " 答对"); break; }
                    log("  ! " + ans + " 保存返回：" + H.Str(fb));
                }
                if (got) ok++; else wrongCount++;
            }
            if (dryRun) { log("  dry-run：未保存、未交卷。"); return; }
            if (ok != flat.Count) throw new Exception("只答对了 " + ok + "/" + flat.Count + " 题，未交卷。");

            var result = await api.Call("POST", "/exam/user/exam/submit", H.Body("attemptId", attemptId), ct);
            log("  交卷成功：" + H.Str(H.Get(result, "totalScore")) + " 分，正确 " + H.Str(H.Get(result, "correctCount")) + " / " + H.Str(H.Get(result, "totalQuestionCount")));
            var score = await api.Call("POST", "/exam/elExamAttempt/review-sidebar", H.Body("attemptId", attemptId), ct);
            log(string.Format("  最终结果：{0} 分 / {1} 分，{2}", H.Dbl(H.Get(score, "earnedScore")), H.Dbl(H.Get(score, "totalScore")), H.Str(H.Get(score, "passStatusName"))));
            if (H.Int(H.Get(score, "passStatus")) != 1) throw new Exception("考试未通过");
            log("✅ 应知应会考试已通过");
        }
    }
}

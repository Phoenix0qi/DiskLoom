using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace DirectoryAtlas
{
    // 固定回环地址；不接收快照提供的服务地址，不走系统代理，不跟随重定向。
    // 仅在用户进入 AI 页并点击检测或提问时访问 Ollama。模型永远不能发起操作。
    internal static class InsightModel
    {
        internal const string Instruction =
            "请仅依据这份去掉名称和路径的目录统计，用中文给出简短的整理建议，引用文件编号或类别及大小。"
            + "没有读取正文，也未核实重复或备份。不要猜测文件内容、生成脚本或直接建议删除。区分总量、下限和明细。";

        static Dictionary<string, object> Request(string method, object body, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var json = new JavaScriptSerializer { MaxJsonLength = 1048576, RecursionLimit = 32 };
            var req = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:11434/api/" + method);
            req.Method = body == null ? "GET" : "POST";
            req.Proxy = null;
            req.AllowAutoRedirect = false;
            req.Timeout = req.ReadWriteTimeout = method == "generate" ? 120000 : method=="tags" ? 2500 : 5000;
            using (token.Register(req.Abort))
            {
                if (body != null)
                {
                    var bytes = Encoding.UTF8.GetBytes(json.Serialize(body));
                    req.ContentType = "application/json";
                    req.ContentLength = bytes.Length;
                    using (var s = req.GetRequestStream()) s.Write(bytes, 0, bytes.Length);
                }
                using (var res = (HttpWebResponse)req.GetResponse())
                using (var src = new StreamReader(res.GetResponseStream(), Encoding.UTF8))
                {
                    if (res.StatusCode != HttpStatusCode.OK) throw new IOException("Ollama 未返回有效响应。");
                    var buf = new char[4096];
                    var b = new StringBuilder();
                    int n;
                    while ((n = src.Read(buf, 0, buf.Length)) > 0)
                    {
                        token.ThrowIfCancellationRequested();
                        if (b.Length + n > json.MaxJsonLength) throw new IOException("本机服务返回的数据过大。");
                        b.Append(buf, 0, n);
                    }
                    var result = json.Deserialize<Dictionary<string, object>>(b.ToString());
                    if (result == null) throw new IOException("本机服务没有返回结果。");
                    return result;
                }
            }
        }

        static bool Remote(Dictionary<string, object> row)
        {
            object v;
            return new[] { "remote_host", "remote_model" }.Any(k => row.TryGetValue(k, out v) && !String.IsNullOrWhiteSpace(v as string));
        }

        internal static string[] LocalModels(Dictionary<string, object> result)
        {
            var names = new List<string>();
            object rows, value;
            if (result.TryGetValue("models", out rows) && rows is IList)
                foreach (var item in (IList)rows)
                {
                    var row = item as Dictionary<string, object>;
                    if (row == null || Remote(row) || !row.TryGetValue("name", out value)) continue;
                    string name = value as string;
                    long size;
                    if (String.IsNullOrWhiteSpace(name) || name.Length > 180 || name.Any(Char.IsControl) ||
                        name.IndexOf("cloud", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        !row.TryGetValue("size", out value) || !long.TryParse(Convert.ToString(value), out size) || size < 1048576) continue;
                    names.Add(name);
                }
            return names.Distinct().ToArray();
        }

        public static string[] List(CancellationToken token) { return LocalModels(Request("tags", null, token)); }

        public static string Ask(string model, string question, string brief, CancellationToken token, string instruction = Instruction)
        {
            if (!List(token).Contains(model)) throw new IOException("所选模型不在本机列表中，请重新检测。");
            var details = Request("show", new { model }, token);
            object info, capabilities;
            if (Remote(details) || !details.TryGetValue("model_info", out info) ||
                !(info is IDictionary) || ((IDictionary)info).Count == 0 ||
                (details.TryGetValue("capabilities", out capabilities) && capabilities is IList && !((IList)capabilities).Contains("completion")))
                throw new IOException("无法确认这是本机文本生成模型，请换一个模型。");
            var answer = Request("generate", new
            {
                model, system = instruction, prompt = brief + "\n\n问题：" + question, stream = false,
                options = new { temperature = 0.2, num_predict = 1024 }
            }, token);
            object value;
            if (!answer.TryGetValue("response", out value) || String.IsNullOrWhiteSpace(value as string))
                throw new IOException("模型没有生成正文，请尝试其他文本模型。");
            object reason;
            return ((string)value).Trim() + (answer.TryGetValue("done_reason", out reason) && (string)reason == "length" ? "\n（已达到生成长度上限）" : "");
        }
    }
}

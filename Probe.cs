using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Web.Script.Serialization;

namespace NodeLatency
{
    internal sealed class Reading
    {
        public string Name = "";
        public string State = "";
        public int Milliseconds;
        public DateTime Taken = DateTime.Now;
        public bool Good { get { return Milliseconds > 0 && State == ""; } }
        public string ShortName { get { return string.IsNullOrWhiteSpace(Name) ? "v2rayN" : Name; } }
        public string Summary { get { return Good ? Milliseconds.ToString() + " ms" : State; } }
    }

    // Keep the controller on loopback and reject redirects. The selected node,
    // not this process, makes the HTTPS request to the test URL.
    internal sealed class Probe
    {
        const string Target = "https://www.google.com/generate_204";
        const string DefaultGroup = "🚀 节点选择";
        const int DefaultPort = 10814;
        const int MaxBodyChars = 262144;
        readonly string group;
        readonly string baseUrl;
        readonly Func<string, int, IDictionary<string, object>> get;

        public Probe()
        {
            string portText = Environment.GetEnvironmentVariable("NODELATENCY_PORT");
            int port = DefaultPort;
            if (!string.IsNullOrWhiteSpace(portText) &&
                (!int.TryParse(portText, NumberStyles.None, CultureInfo.InvariantCulture, out port)
                 || port < 1 || port > 65535))
            {
                throw new ArgumentException("NODELATENCY_PORT 应为 1 至 65535 之间的整数。");
            }
            string selected = Environment.GetEnvironmentVariable("NODELATENCY_GROUP");
            group = string.IsNullOrWhiteSpace(selected) ? DefaultGroup : selected;
            baseUrl = "http://127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture) + "/";
            get = Read;
        }

        // Test seam for a deterministic, in-memory controller.
        internal Probe(string groupName, Func<string, int, IDictionary<string, object>> read)
        {
            group = groupName;
            get = read;
        }

        IDictionary<string, object> Read(string path, int timeout)
        {
            var request = (HttpWebRequest)WebRequest.Create(baseUrl + path);
            request.Method = "GET";
            request.Proxy = null;
            request.AllowAutoRedirect = false;
            request.KeepAlive = false;
            request.Timeout = timeout;
            request.ReadWriteTimeout = timeout;
            request.UseDefaultCredentials = false;
            request.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.BypassCache);

            using (var response = (HttpWebResponse)request.GetResponse())
            using (var reader = new StreamReader(response.GetResponseStream(), System.Text.Encoding.UTF8))
            {
                if (response.StatusCode != HttpStatusCode.OK) throw new InvalidDataException();
                char[] buffer = new char[4096];
                var json = new System.Text.StringBuilder();
                int count;
                while ((count = reader.Read(buffer, 0, buffer.Length)) != 0)
                {
                    if (json.Length + count > MaxBodyChars) throw new InvalidDataException();
                    json.Append(buffer, 0, count);
                }
                return new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json.ToString());
            }
        }

        static string Str(IDictionary<string, object> data, string key)
        {
            object value;
            return data != null && data.TryGetValue(key, out value) && value != null ? value.ToString() : "";
        }

        static string ProxyPath(string name)
        {
            if (name == "." || name == "..") throw new InvalidDataException();
            return "proxies/" + Uri.EscapeDataString(name);
        }

        // Follow nested selectors to an individual node. Reject cycles and
        // ambiguous groups so a delay can never be assigned to the wrong leaf.
        string Resolve()
        {
            string mode = Str(get("configs", 1600), "mode").ToLowerInvariant();
            if (mode == "direct") return "DIRECT";
            if (mode != "rule" && mode != "global") return "";
            string name = mode == "global" ? "GLOBAL" : group;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < 7; i++)
            {
                if (name == "DIRECT" || name == "REJECT" || name == "REJECT-DROP") return name;
                if (!seen.Add(name)) return "";
                var info = get(ProxyPath(name), 1800);
                string next = Str(info, "now");
                if (next == "")
                {
                    if (i == 0 || Str(info, "name") != name || info.ContainsKey("all")) return "";
                    return name;
                }
                name = next;
            }
            return "";
        }

        static Reading Result(string name, string state, int ms = 0)
        {
            return new Reading { Name = name, State = state, Milliseconds = ms };
        }

        public Reading Measure()
        {
            string name = "";
            bool testing = false;
            try
            {
                name = Resolve();
                if (name == "") return Result("", "未找到节点");
                if (name == "DIRECT") return Result("直连模式", "未用代理");
                if (name == "REJECT" || name == "REJECT-DROP") return Result("阻止连接", "未用代理");

                testing = true;
                string path = ProxyPath(name) + "/delay?timeout=10000&url=" + Uri.EscapeDataString(Target);
                var response = get(path, 12100);
                testing = false;

                // A node switch while the request was in flight invalidates the sample.
                string after = Resolve();
                if (after != name) return Result(after, "正在切换");
                int ms;
                if (!int.TryParse(Str(response, "delay"), out ms) || ms <= 0) return Result(name, "测试失败");
                return ms >= 10000 ? Result(name, "测试超时") : Result(name, "", ms);
            }
            catch (WebException e)
            {
                var response = e.Response as HttpWebResponse;
                int code = response == null ? 0 : (int)response.StatusCode;
                if (response != null) response.Close();
                if (code == 401 || code == 403) return Result("", "接口需授权");
                if (code == 404) return Result("", "未找到节点");
                if (e.Status == WebExceptionStatus.ConnectFailure) return Result("", "等待 v2rayN");
                if (testing && (code == 504 || code == 408 || e.Status == WebExceptionStatus.Timeout))
                    return Result(name, "测试超时");
                return Result(name, testing ? "测试失败" : "接口不可用");
            }
            catch (Exception)
            {
                return Result(name, testing ? "测试失败" : "接口不可用");
            }
        }
    }
}

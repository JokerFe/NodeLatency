using System;
using System.Collections.Generic;
using System.Net;

namespace NodeLatency
{
    // A scripted, in-memory substitute for the controller. No HTTP listener required.
    internal static class ProbeTests
    {
        static IDictionary<string, object> Data(string key, object value)
        {
            return new Dictionary<string, object> { { key, value } };
        }

        static void Check(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException(description);
            Console.WriteLine("PASS " + description);
        }

        internal static void Run()
        {
            string mode = "rule", leaf = "Demo #1";
            int delay = 283, requests = 0;
            bool change = false, cycle = false, timeout = false;
            var controller = new Probe("One", delegate(string path, int ms)
            {
                if (path == "configs") return Data("mode", mode);
                if (path == "proxies/One" || path == "proxies/GLOBAL") return Data("now", "Two");
                if (path == "proxies/Two") return Data("now", cycle ? "One" : leaf);
                if (path == "proxies/" + Uri.EscapeDataString(leaf)) return Data("name", leaf);
                if (path.StartsWith("proxies/Demo%20%231/delay?timeout=10000&url=", StringComparison.Ordinal))
                {
                    requests++;
                    if (change) leaf = "Demo #2";
                    if (timeout) throw new WebException("Timeout", WebExceptionStatus.Timeout);
                    return Data("delay", delay);
                }
                throw new InvalidOperationException("Unexpected endpoint");
            });

            Reading result = controller.Measure();
            Check(result.Good && result.Name == leaf && result.Milliseconds == 283 && requests == 1,
                "nested selector and URL encoding");
            mode = "direct";
            Check(controller.Measure().State == "未用代理" && requests == 1, "direct mode skips the delay request");
            mode = "rule";
            leaf = "REJECT";
            Check(controller.Measure().State == "未用代理" && requests == 1, "blocked route skips the delay request");
            cycle = true;
            Check(controller.Measure().State == "未找到节点" && requests == 1, "selector cycle");
            cycle = false;
            leaf = "Demo #1";
            delay = 0;
            Check(controller.Measure().State == "测试失败", "reject a zero delay");
            delay = 10000;
            Check(controller.Measure().State == "测试超时", "timeout boundary");
            timeout = true;
            Check(controller.Measure().State == "测试超时", "HTTP timeout");
            timeout = false;
            mode = "global";
            delay = 1685;
            Check(controller.Measure().Milliseconds == 1685, "global selector");
            change = true;
            result = controller.Measure();
            Check(!result.Good && result.Name == "Demo #2" && result.State == "正在切换", "discard a stale sample");
            var offline = new Probe("One", delegate { throw new WebException("Offline", WebExceptionStatus.ConnectFailure); });
            Check(offline.Measure().State == "等待 v2rayN", "offline controller");
        }
    }
}

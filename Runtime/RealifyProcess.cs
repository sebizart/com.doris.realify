using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Doris.Realify
{
    [Serializable]
    public class RealifyMessage
    {
        public const string Tag = "@@REALIFY ";

        public string type;
        public int id;
        public string text;
        public float value;
        public string output;
        public string phase;
        public float seconds;
        public string msg;
        public string[] args;

        public string Text => RealifyText.Message(msg, args, text);

        public static bool TryParse(string line, out RealifyMessage message)
        {
            message = null;
            if (line == null || !line.StartsWith(Tag, StringComparison.Ordinal))
                return false;
            try
            {
                message = JsonUtility.FromJson<RealifyMessage>(line.Substring(Tag.Length));
            }
            catch (ArgumentException)
            {
                return false;
            }
            return message != null && !string.IsNullOrEmpty(message.type);
        }
    }

    public static class RealifyProcess
    {
        public static Process Start(string exe, string arguments, IDictionary<string, string> env, Action<string> onOutput, Action<string> onError, bool redirectInput = false)
        {
            var info = new ProcessStartInfo(exe, arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = redirectInput,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                WorkingDirectory = RealifyEnvironment.Root,
            };
            info.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
            info.EnvironmentVariables["PYTHONUNBUFFERED"] = "1";
            info.EnvironmentVariables["NO_COLOR"] = "1";
            if (env != null)
                foreach (var kv in env)
                    info.EnvironmentVariables[kv.Key] = kv.Value;
            var p = new Process { StartInfo = info, EnableRaisingEvents = true };
            p.OutputDataReceived += (_, e) => { if (e.Data != null) onOutput?.Invoke(e.Data); };
            p.ErrorDataReceived += (_, e) => { if (e.Data != null) onError?.Invoke(e.Data); };
            p.Start();
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            return p;
        }

        public static async Task<int> RunAsync(string exe, string arguments, IDictionary<string, string> env, Action<string> onOutput, Action<string> onError, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var p = Start(exe, arguments, env, onOutput, onError);
            using (ct.Register(() => Kill(p)))
            {
                int code = await Task.Run(() =>
                {
                    p.WaitForExit();
                    return p.ExitCode;
                }).ConfigureAwait(false);
                p.Dispose();
                ct.ThrowIfCancellationRequested();
                return code;
            }
        }

        public static void Kill(Process p)
        {
            try
            {
                if (p == null || p.HasExited)
                    return;
                using (var killer = Process.Start(new ProcessStartInfo("taskkill", $"/T /F /PID {p.Id}") { UseShellExecute = false, CreateNoWindow = true }))
                    killer?.WaitForExit(5000);
                if (!p.HasExited)
                    p.Kill();
            }
            catch (InvalidOperationException)
            {
            }
            catch (System.ComponentModel.Win32Exception)
            {
            }
        }

        public static string Quote(string arg) => "\"" + arg.Replace("\"", "\\\"") + "\"";
    }
}

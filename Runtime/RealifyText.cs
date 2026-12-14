using System;
using System.Globalization;

namespace Doris.Realify
{
    public static class RealifyText
    {
        public const string Prefix = "ID_Realify_";

        public static Func<string, string> Resolver;
        public static event Action Changed;

        public static string T(string id, string fallback)
        {
            var value = Resolver?.Invoke(Prefix + id);
            return string.IsNullOrEmpty(value) ? fallback : value;
        }

        public static string F(string id, string fallback, params object[] args)
        {
            try
            {
                return string.Format(T(id, fallback), args);
            }
            catch (FormatException)
            {
                return string.Format(fallback, args);
            }
        }

        public static string Message(string msg, string[] args, string text)
        {
            if (string.IsNullOrEmpty(msg))
                return text;
            var template = Resolver?.Invoke(Prefix + "Py_" + msg);
            if (string.IsNullOrEmpty(template))
                return text;
            try
            {
                return string.Format(template, (object[])(args ?? Array.Empty<string>()));
            }
            catch (FormatException)
            {
                return text;
            }
        }

        public static CultureInfo Culture
        {
            get
            {
                try
                {
                    return CultureInfo.GetCultureInfo(T("Culture", "fr-FR"));
                }
                catch (CultureNotFoundException)
                {
                    return CultureInfo.InvariantCulture;
                }
            }
        }

        public static void RaiseChanged() => Changed?.Invoke();
    }
}

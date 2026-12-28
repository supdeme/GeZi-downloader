// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Web.Script.Serialization;

namespace GeZi.Core.Api
{
    /// <summary>各网盘 JSON 响应的通用取值工具。</summary>
    public static class PanJson
    {
        public static object Deserialize(string json)
        {
            if (string.IsNullOrEmpty(json))
                return null;
            try
            {
                return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(json);
            }
            catch
            {
                return null;
            }
        }

        public static string Serialize(object o)
        {
            return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(o);
        }

        public static Dictionary<string, object> AsDict(object o)
        {
            return o as Dictionary<string, object>;
        }

        public static object[] AsArray(object o)
        {
            return o as object[];
        }

        public static object Get(Dictionary<string, object> d, string key)
        {
            if (d == null || key == null)
                return null;
            object v;
            return d.TryGetValue(key, out v) ? v : null;
        }

        /// <summary>同上，但直接接受任意对象（不是字典时返回 null）。</summary>
        public static object Get(object o, string key)
        {
            return Get(AsDict(o), key);
        }

        /// <summary>按路径逐层取值：GetPath(dict, "data", "list")。</summary>
        public static object GetPath(object root, params string[] path)
        {
            object cur = root;
            foreach (var key in path)
            {
                cur = Get(AsDict(cur), key);
                if (cur == null)
                    return null;
            }
            return cur;
        }

        public static string AsString(object o)
        {
            if (o == null)
                return null;
            var s = o as string;
            if (s != null)
                return s;
            if (o is bool)
                return (bool)o ? "true" : "false";
            return Convert.ToString(o, CultureInfo.InvariantCulture);
        }

        public static long AsLong(object o)
        {
            if (o == null)
                return 0;
            if (o is long)
                return (long)o;
            if (o is int)
                return (int)o;
            if (o is double)
                return (long)(double)o;
            if (o is decimal)
                return (long)(decimal)o;
            long parsed;
            if (long.TryParse(AsString(o), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                return parsed;
            return 0;
        }

        public static int AsInt(object o)
        {
            var v = AsLong(o);
            if (v > int.MaxValue) return int.MaxValue;
            if (v < int.MinValue) return int.MinValue;
            return (int)v;
        }

        public static bool AsBool(object o)
        {
            if (o is bool)
                return (bool)o;
            var v = AsLong(o);
            return v != 0;
        }
    }
}
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media;

namespace ClockWidget
{
    // 윈도우에 설치하지 않고 설정 폴더(fonts)에 넣어 쓰는 글꼴.
    // 글꼴 이름마다 폴더를 하나 두고 "./fonts/폴더/#글꼴 이름"으로 저장함.
    // 폴더 단위로 찾아야 굵기(Light, Bold ...)마다 맞는 파일을 고름
    static class FontFiles
    {
        public const string Prefix = "./fonts/";
        public static readonly Uri Base = new Uri(Settings.Folder + Path.DirectorySeparatorChar);
        static string Dir { get { return Path.Combine(Settings.Folder, "fonts"); } }
        static readonly string[] Extensions = { ".ttf", ".otf", ".ttc" };
        static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-us"), Korean = CultureInfo.GetCultureInfo("ko-kr");

        public static bool IsCustom(string source) { return source.StartsWith(Prefix, StringComparison.Ordinal); }

        public static FontFamily Family(string source) { return new FontFamily(Base, source); }

        static bool IsFontFile(string path) { return Array.IndexOf(Extensions, Path.GetExtension(path).ToLowerInvariant()) >= 0; }

        // 파일 하나의 글꼴 이름(영어 이름, 한국어 이름). Fonts.GetFontFamilies는 같은 폴더의 다른 파일까지 읽으므로 쓰지 않음
        static bool Read(string file, out string name, out string display)
        {
            GlyphTypeface g = new GlyphTypeface(new Uri(file));
            name = Pick(g.FamilyNames, English);
            if (!g.FamilyNames.TryGetValue(Korean, out display) || display == "") display = name;
            return name != "";
        }

        static string Pick(IDictionary<CultureInfo, string> names, CultureInfo language)
        {
            string v;
            if (names.TryGetValue(language, out v) && v != "") return v;
            foreach (string s in names.Values) if (s != "") return s;
            return "";
        }

        // 추가한 글꼴 목록. 같은 이름은 한 번만
        public static List<FontItem> List()
        {
            List<FontItem> items = new List<FontItem>();
            if (!Directory.Exists(Dir)) return items;
            HashSet<string> seen = new HashSet<string>();
            foreach (string folder in Directory.GetDirectories(Dir))
                foreach (string file in Directory.GetFiles(folder))
                    AddItem(items, seen, file, Prefix + Path.GetFileName(folder) + "/#");
            // 폴더를 쓰기 전 방식으로 넣은 파일
            foreach (string file in Directory.GetFiles(Dir))
                AddItem(items, seen, file, Prefix + Path.GetFileName(file) + "#");
            items.Sort(delegate(FontItem a, FontItem b) { return string.Compare(a.Name, b.Name, StringComparison.CurrentCulture); });
            return items;
        }

        static void AddItem(List<FontItem> items, HashSet<string> seen, string file, string location)
        {
            if (!IsFontFile(file)) return;
            string name, display;
            try { if (!Read(file, out name, out display)) return; }
            catch (Exception) { return; }   // 읽을 수 없는 파일은 건너뜀
            string source = location + name;
            if (seen.Add(source)) items.Add(new FontItem(display, Family(source), L.T("추가한 글꼴")));
        }

        // 파일을 글꼴 이름의 폴더로 복사하고 저장할 글꼴 이름을 돌려줌. 글꼴이 아니면 InvalidDataException
        public static string Add(string path)
        {
            string name, display;
            if (!IsFontFile(path)) throw new InvalidDataException();
            try { if (!Read(path, out name, out display)) throw new InvalidDataException(); }
            catch (InvalidDataException) { throw; }
            catch (Exception) { throw new InvalidDataException(); }

            string folder = Path.Combine(Dir, FolderName(name));
            Directory.CreateDirectory(folder);
            string ext = Path.GetExtension(path).ToLowerInvariant();
            string stem = Safe(Path.GetFileNameWithoutExtension(path));
            if (stem == "") stem = "font";
            byte[] data = File.ReadAllBytes(path);
            string target = Path.Combine(folder, stem + ext);
            for (int n = 2; File.Exists(target) && !Same(File.ReadAllBytes(target), data); n++)
                target = Path.Combine(folder, stem + "-" + n + ext);
            if (!File.Exists(target)) File.WriteAllBytes(target, data);
            return Prefix + Path.GetFileName(folder) + "/#" + name;
        }

        // 글꼴 경로에 쓸 수 있는 글자만 남김. 영어가 없는 이름은 이름에서 만든 번호를 씀
        static string FolderName(string name)
        {
            string safe = Safe(name);
            if (safe != "") return safe;
            uint hash = 2166136261;
            foreach (byte b in Encoding.UTF8.GetBytes(name)) hash = (hash ^ b) * 16777619;
            return "font-" + hash.ToString("x8");
        }

        static string Safe(string text) { return Regex.Replace(text, "[^A-Za-z0-9._-]+", "_").Trim('_', '.'); }

        // 이 글꼴의 파일(폴더)을 지움
        public static bool Remove(string source)
        {
            string location = LocationOf(source);
            if (location == null) return false;
            string path = Path.Combine(Dir, location.TrimEnd('/'));
            if (location.IndexOfAny(new char[] { '\\', ':' }) >= 0 || location.Contains("..")) return false;
            try
            {
                if (location.EndsWith("/")) { if (Directory.Exists(path)) Directory.Delete(path, true); }
                else File.Delete(path);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        // "./fonts/폴더/#이름" → "폴더/", "./fonts/파일.ttf#이름" → "파일.ttf"
        public static string LocationOf(string source)
        {
            if (!IsCustom(source)) return null;
            string rest = source.Substring(Prefix.Length);
            int hash = rest.IndexOf('#');
            rest = hash < 0 ? rest : rest.Substring(0, hash);
            return rest == "" || rest == "/" ? null : rest;
        }

        static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
    }
}

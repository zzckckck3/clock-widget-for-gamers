using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Markup;
using System.Windows.Media;

namespace ClockWidget
{
    // 윈도우에 설치하지 않고 설정 폴더(fonts)에 넣어 쓰는 글꼴.
    // 글꼴 이름은 "./fonts/파일이름.ttf#글꼴 이름" 꼴로 저장하고, 설정 폴더를 기준으로 찾음
    static class FontFiles
    {
        public const string Prefix = "./fonts/";
        public static readonly Uri Base = new Uri(Settings.Folder + Path.DirectorySeparatorChar);
        static string Dir { get { return Path.Combine(Settings.Folder, "fonts"); } }
        static readonly string[] Extensions = { ".ttf", ".otf", ".ttc" };

        public static bool IsCustom(string source) { return source.StartsWith(Prefix, StringComparison.Ordinal); }

        public static FontFamily Family(string source) { return new FontFamily(Base, source); }

        // 추가한 글꼴 목록
        public static List<FontItem> List()
        {
            List<FontItem> items = new List<FontItem>();
            if (!Directory.Exists(Dir)) return items;
            foreach (string file in Directory.GetFiles(Dir))
            {
                if (Array.IndexOf(Extensions, Path.GetExtension(file).ToLowerInvariant()) < 0) continue;
                try
                {
                    foreach (FontFamily f in Fonts.GetFontFamilies(new Uri(file)))
                    {
                        string name = NameOf(f);
                        if (name == "") continue;
                        items.Add(new FontItem(DisplayName(f, name), Family(Prefix + Path.GetFileName(file) + "#" + name), L.T("추가한 글꼴")));
                    }
                }
                catch (Exception) { /* 읽을 수 없는 파일은 건너뜀 */ }
            }
            items.Sort(delegate(FontItem a, FontItem b) { return string.Compare(a.Name, b.Name, StringComparison.CurrentCulture); });
            return items;
        }

        // 파일을 설정 폴더로 복사하고, 그 안의 글꼴 이름들을 돌려줌. 글꼴이 아니면 InvalidDataException
        public static List<string> Add(string path)
        {
            List<string> names = new List<string>();
            foreach (FontFamily f in Fonts.GetFontFamilies(new Uri(path)))
            {
                string name = NameOf(f);
                if (name != "" && !names.Contains(name)) names.Add(name);
            }
            if (names.Count == 0) throw new InvalidDataException();

            Directory.CreateDirectory(Dir);
            string ext = Path.GetExtension(path).ToLowerInvariant();
            // 글꼴 경로에 쓸 수 있는 글자만 남김
            string stem = Regex.Replace(Path.GetFileNameWithoutExtension(path), "[^A-Za-z0-9._-]", "_").Trim('_', '.');
            if (stem == "") stem = "font";
            byte[] data = File.ReadAllBytes(path);
            string target = Path.Combine(Dir, stem + ext);
            for (int n = 2; File.Exists(target) && !Same(File.ReadAllBytes(target), data); n++)
                target = Path.Combine(Dir, stem + "-" + n + ext);
            if (!File.Exists(target)) File.WriteAllBytes(target, data);

            List<string> sources = new List<string>();
            foreach (string name in names) sources.Add(Prefix + Path.GetFileName(target) + "#" + name);
            return sources;
        }

        // 글꼴 파일을 지움. 같은 파일에 든 다른 글꼴도 함께 사라짐
        public static bool Remove(string source)
        {
            if (!IsCustom(source)) return false;
            string rest = source.Substring(Prefix.Length);
            int hash = rest.IndexOf('#');
            string file = hash < 0 ? rest : rest.Substring(0, hash);
            if (file == "" || file.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return false;
            try { File.Delete(Path.Combine(Dir, file)); return true; }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        static string NameOf(FontFamily f)
        {
            int i = f.Source.LastIndexOf('#');
            if (i >= 0 && i < f.Source.Length - 1) return f.Source.Substring(i + 1);
            foreach (string v in f.FamilyNames.Values) return v;
            return "";
        }

        static string DisplayName(FontFamily f, string fallback)
        {
            string name;
            return f.FamilyNames.TryGetValue(XmlLanguage.GetLanguage("ko-kr"), out name) ? name : fallback;
        }

        static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
    }
}

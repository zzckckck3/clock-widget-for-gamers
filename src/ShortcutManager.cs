using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.IO.Path;

namespace ClockWidget
{
    // 바로가기 칸과 편집 창
    class ShortcutManager
    {
        static readonly string LocalFolder = "shortcuts";   // 설정 폴더 안에 두는 복사본 위치

        readonly Settings cfg;
        readonly Window clock;
        readonly UniformGrid grid;
        readonly Dictionary<string, ImageSource> icons = new Dictionary<string, ImageSource>();
        readonly HashSet<string> loading = new HashSet<string>();
        // 아이콘을 못 읽은 열쇠: 다시 해 볼 시각과 실패 횟수. 실패할수록 2분, 4분 … 최대 30분 뒤에 다시
        class Failure { public DateTime Retry; public int Count; }
        readonly Dictionary<string, Failure> failed = new Dictionary<string, Failure>();
        readonly System.Windows.Threading.DispatcherTimer retryTimer;
        Window editor;
        bool syncing;

        public ShortcutManager(Settings cfg, Window clock)
        {
            this.cfg = cfg;
            this.clock = clock;
            grid = (UniformGrid)clock.FindName("ShortcutGrid");
            clock.AllowDrop = true;
            HookDrop(clock);
            retryTimer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background, clock.Dispatcher);
            retryTimer.Interval = TimeSpan.FromMinutes(1);
            retryTimer.Tick += delegate { RetryIcons(); };
        }

        // 1분마다: 지운 바로가기의 실패 기록은 버리고, 때가 된 것만 다시 읽음
        void RetryIcons()
        {
            HashSet<string> current = new HashSet<string>();
            foreach (Shortcut s in cfg.Shortcuts) current.Add(IconKey(s));
            foreach (string key in new List<string>(failed.Keys)) if (!current.Contains(key)) failed.Remove(key);
            if (failed.Count == 0) { retryTimer.Stop(); return; }
            LoadIcons();
        }

        public static TimeSpan RetryDelay(int failures)
        {
            double minutes = 2 * Math.Pow(2, Math.Max(0, Math.Min(failures, 10) - 1));
            return TimeSpan.FromMinutes(Math.Min(30, minutes));
        }

        // 못 읽은 아이콘 중 다시 해 볼 때가 된 것인지
        bool Waiting(string key, DateTime now)
        {
            Failure f;
            return failed.TryGetValue(key, out f) && now < f.Retry;
        }

        // ---------- 대상 ----------
        // 한 글자짜리는 드라이브 문자(C:)이므로 주소로 보지 않음
        static bool IsUrl(string target) { return Regex.IsMatch(target, @"^[A-Za-z][A-Za-z0-9+.\-]+:"); }

        static string Resolve(string path)
        {
            return IsUrl(path) ? path : Path.Combine(Settings.Folder, path);
        }

        static string HostOf(string url)
        {
            Uri u;
            string host = Uri.TryCreate(url, UriKind.Absolute, out u) && u.Host != "" ? u.Host : url;
            return host.StartsWith("www.") ? host.Substring(4) : host;
        }

        void Open(Shortcut s)
        {
            string target = Resolve(s.Target);
            try
            {
                ProcessStartInfo info = new ProcessStartInfo(target);
                info.UseShellExecute = true;
                if (!IsUrl(target) && File.Exists(target) && Path.IsPathRooted(s.Target))
                    info.WorkingDirectory = Path.GetDirectoryName(target);
                using (Process.Start(info)) { }
            }
            catch (Win32Exception ex)
            {
                const int cancelled = 1223;     // 관리자 권한 확인 창에서 취소
                if (ex.NativeErrorCode != cancelled) ShowOpenError(s);
            }
            catch (FileNotFoundException) { ShowOpenError(s); }
        }

        static void ShowOpenError(Shortcut s)
        {
            Program.ShowMessage(string.Format(L.T("'{0}'을(를) 열 수 없습니다.\n파일이 옮겨졌거나 삭제되었는지 확인해 주세요.\n\n{1}"), s.Name, Resolve(s.Target)));
        }

        // ---------- 추가 / 삭제 ----------
        void AddPath(string path)
        {
            Shortcut s = new Shortcut();
            s.Target = path;
            s.Name = Path.GetFileNameWithoutExtension(path);
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (Directory.Exists(path))
            {
                s.Name = Path.GetFileName(path.TrimEnd('\\'));
                if (s.Name == "") s.Name = path;
            }
            else if (ext == ".lnk" || ext == ".url")
            {
                // 바탕화면의 원본을 지워도 쓸 수 있도록 복사해 둠
                s.Target = CopyLocal(path, s.Id + ext);
            }
            else if (ext == ".exe")
            {
                string description = FileVersionInfo.GetVersionInfo(path).FileDescription;
                if (!string.IsNullOrEmpty(description) && description.Trim() != "") s.Name = description.Trim();
            }
            cfg.Shortcuts.Add(s);
        }

        void AddUrlText(string text)
        {
            text = text.Trim();
            if (text == "") return;
            if (!IsUrl(text) || Regex.IsMatch(text, @"^[^/]+:\d+(/|$)")) text = "https://" + text;
            Shortcut s = new Shortcut();
            s.Target = text;
            s.Name = HostOf(text);
            cfg.Shortcuts.Add(s);
        }

        static string CopyLocal(string source, string name) { return SaveLocal(File.ReadAllBytes(source), name); }

        static string SaveLocal(byte[] data, string name)
        {
            Directory.CreateDirectory(Path.Combine(Settings.Folder, LocalFolder));
            string relative = Path.Combine(LocalFolder, name);
            File.WriteAllBytes(Path.Combine(Settings.Folder, relative), data);
            return relative;
        }

        // 위젯이 만든 복사본만 지움. 프리셋에서 쓰는 파일과 원본 파일은 남김
        void DeleteLocal(string relative)
        {
            if (relative.StartsWith(LocalFolder + "\\")) cfg.DeleteIfUnused(relative);
        }

        void Remove(Shortcut s)
        {
            cfg.Shortcuts.Remove(s);
            DeleteLocal(s.Target);
            DeleteLocal(s.Icon);
            Changed();
        }

        void Changed()
        {
            cfg.Dirty = true;
            Render();
            RefreshEditor();
        }

        void HookDrop(Window w)
        {
            DragEventHandler over = delegate(object o, DragEventArgs e)
            {
                bool ok = e.Data.GetDataPresent(DataFormats.FileDrop) || DroppedUrl(e.Data) != null;
                e.Effects = !ok ? DragDropEffects.None :
                    (e.AllowedEffects & DragDropEffects.Link) != 0 ? DragDropEffects.Link : DragDropEffects.Copy;
                e.Handled = true;
            };
            w.PreviewDragEnter += over;
            w.PreviewDragOver += over;
            w.PreviewDrop += delegate(object o, DragEventArgs e)
            {
                e.Handled = true;
                string url = DroppedUrl(e.Data);
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (url != null) AddUrlText(url);
                else if (files != null) AddFiles(files);
                else return;
                cfg.ShowShortcuts = true;
                Changed();
            };
        }

        void AddFiles(string[] files)
        {
            foreach (string f in files)
            {
                try { AddPath(f); }
                catch (IOException) { Program.ShowMessage(L.T("추가하지 못했습니다.\n") + f); }
                catch (UnauthorizedAccessException) { Program.ShowMessage(L.T("추가하지 못했습니다.\n") + f); }
            }
        }

        static string DroppedUrl(IDataObject data)
        {
            if (data.GetDataPresent(DataFormats.FileDrop)) return null;
            string text = data.GetData(DataFormats.UnicodeText) as string;
            if (text == null) return null;
            text = text.Split('\n')[0].Trim();
            return Regex.IsMatch(text, @"^https?://\S+$", RegexOptions.IgnoreCase) ? text : null;
        }

        // ---------- 시계의 바로가기 칸 ----------
        int Columns { get { return Math.Max(1, cfg.Vertical ? cfg.ShortcutColumnsVertical : cfg.ShortcutColumns); } }

        public void Render()
        {
            grid.Children.Clear();
            bool plus = cfg.ShortcutAdd || cfg.Shortcuts.Count == 0;
            int count = cfg.Shortcuts.Count + (plus ? 1 : 0);
            grid.Visibility = cfg.ShowShortcuts ? Visibility.Visible : Visibility.Collapsed;
            if (!cfg.ShowShortcuts) return;

            Dock dock;
            if (!Enum.TryParse(cfg.ShortcutDock, out dock)) dock = Dock.Bottom;
            DockPanel.SetDock(grid, dock);
            double gap = 0;     // 간격은 자동 배치 격자가 정함
            grid.Margin = new Thickness(dock == Dock.Right ? gap : 0, dock == Dock.Bottom ? gap : 0,
                                        dock == Dock.Left ? gap : 0, dock == Dock.Top ? gap : 0);
            grid.Columns = Math.Min(Columns, count);

            foreach (Shortcut item in cfg.Shortcuts)
            {
                Shortcut s = item;
                Button b = MakeTile(IconView(s, cfg.ShortcutSize), s.Name);
                b.ToolTip = s.Name;
                b.Click += delegate { Open(s); };
                b.ContextMenu = new ContextMenu();
                AddMenu(b.ContextMenu, L.T("열기"), delegate { Open(s); });
                AddMenu(b.ContextMenu, L.T("바로가기 편집..."), ShowEditor);
                AddMenu(b.ContextMenu, L.T("제거"), delegate { Remove(s); });
                grid.Children.Add(b);
            }
            if (plus)
            {
                Button b = MakeTile(PlusView(cfg.ShortcutSize), L.T("추가"));
                b.ToolTip = L.T("바로가기 추가 (파일을 여기로 끌어다 놓아도 됩니다)");
                b.Click += delegate { ShowEditor(); };
                grid.Children.Add(b);
            }
            UpdateColor();
            LoadIcons();
        }

        static void AddMenu(ContextMenu menu, string text, Action run)
        {
            MenuItem m = new MenuItem();
            m.Header = text;
            m.Click += delegate { menu.Dispatcher.BeginInvoke(run); };
            menu.Items.Add(m);
        }

        Button MakeTile(UIElement icon, string name)
        {
            StackPanel panel = new StackPanel();
            panel.Children.Add(icon);
            if (cfg.ShortcutNames)
            {
                TextBlock t = new TextBlock();
                t.Text = name;
                StyleName(t);
                t.Margin = new Thickness(0, 3, 0, 0);
                t.MaxWidth = Math.Max(cfg.Styles["Shortcut"].Size * 5.2, cfg.ShortcutSize + 14);
                t.HorizontalAlignment = HorizontalAlignment.Center;
                t.TextTrimming = TextTrimming.CharacterEllipsis;
                panel.Children.Add(t);
            }
            Button b = new Button();
            b.Style = (Style)clock.Resources["Tile"];
            b.Margin = new Thickness(Math.Max(0, cfg.ShortcutGap) / 2);
            b.Padding = new Thickness(Math.Max(0, cfg.ShortcutPadding));
            b.Content = panel;
            return b;
        }

        public void UpdateColor()
        {
            Brush fg = Program.MakeBrush(cfg.TextColor);
            foreach (Button b in grid.Children)
            {
                b.Foreground = fg;
                foreach (UIElement e in ((StackPanel)b.Content).Children) if (e is TextBlock) StyleName((TextBlock)e);
            }
        }

        void StyleName(TextBlock t)
        {
            TextStyle s = cfg.Styles["Shortcut"];
            t.FontFamily = OutlinedText.FamilyOf(s);
            t.FontWeight = (FontWeight)new FontWeightConverter().ConvertFromInvariantString(s.Weight);
            t.FontSize = s.Size;
            t.Foreground = Program.MakeBrush(OutlinedText.ColorOf(cfg, "Shortcut"));
        }

        static UIElement PlusView(double size)
        {
            Grid g = new Grid();
            g.Width = g.Height = size;
            g.Opacity = 0.6;
            Rectangle r = new Rectangle();
            r.RadiusX = r.RadiusY = size / 5;
            r.StrokeThickness = 1.4;
            r.StrokeDashArray = new DoubleCollection(new double[] { 3, 2.5 });
            r.SetBinding(Shape.StrokeProperty, ForegroundOfButton());
            AddPlus(g, size);
            g.Children.Add(r);
            return g;
        }

        static void AddPlus(Grid g, double size)
        {
            for (int i = 0; i < 2; i++)
            {
                Rectangle bar = new Rectangle();
                bar.Width = i == 0 ? size * 0.4 : 1.6;
                bar.Height = i == 0 ? 1.6 : size * 0.4;
                bar.SetBinding(Shape.FillProperty, ForegroundOfButton());
                g.Children.Add(bar);
            }
        }

        static System.Windows.Data.Binding ForegroundOfButton()
        {
            System.Windows.Data.Binding b = new System.Windows.Data.Binding("Foreground");
            b.RelativeSource = new System.Windows.Data.RelativeSource(
                System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Button), 1);
            return b;
        }

        // ---------- 아이콘 ----------
        static string IconKey(Shortcut s) { return s.Id + "|" + s.Icon; }

        UIElement IconView(Shortcut s, double size)
        {
            if (s.Label.Trim() != "") return LabelView(s, size);
            ImageSource source;
            if (icons.TryGetValue(IconKey(s), out source) && source != null)
            {
                Image img = new Image();
                img.Source = source;
                img.Width = img.Height = size;
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                return img;
            }
            // 웹 주소이거나 아이콘을 찾지 못하면 첫 글자로 표시
            Border box = new Border();
            box.Width = box.Height = size;
            box.CornerRadius = new CornerRadius(size / 5);
            box.Background = Program.MakeBrush(ColorOf(s));
            TextBlock t = new TextBlock();
            t.Text = s.Name != "" ? s.Name.Substring(0, 1).ToUpperInvariant() : "?";
            t.FontSize = size * 0.5;
            t.Foreground = Brushes.White;
            t.HorizontalAlignment = HorizontalAlignment.Center;
            t.VerticalAlignment = VerticalAlignment.Center;
            box.Child = t;
            return box;
        }

        static string ColorOf(Shortcut s)
        {
            string[] palette = { "#5B7FC7", "#4C9A84", "#B7739A", "#C08552", "#7B6DB5", "#5A8F9E" };
            int sum = 0;
            foreach (char c in s.Target) sum += c;
            return palette[sum % palette.Length];
        }

        // 띄어쓰기가 있으면 가운데에 가까운 띄어쓰기에서, 한글·한자 3자 이상은 글자 수 절반에서 줄을 나눔. 영어 단어는 자르지 않음
        static string TwoLines(string text)
        {
            int best = -1;
            for (int i = 0; i < text.Length; i++)
                if (text[i] == ' ' && (best < 0 || Math.Abs(i - text.Length / 2.0) < Math.Abs(best - text.Length / 2.0))) best = i;
            if (best > 0) return text.Substring(0, best).Trim() + "\n" + text.Substring(best + 1).Trim();
            bool wide = false;
            foreach (char c in text) if (c >= 0x1100) wide = true;
            if (!wide || text.Length <= 2) return text;
            int half = (text.Length + 1) / 2;
            return text.Substring(0, half) + "\n" + text.Substring(half);
        }

        // 아이콘 대신 글자. 3자 이상은 두 줄로 나눠 크게 보이게 하고, 길면 칸에 맞게 작아짐
        static UIElement LabelView(Shortcut s, double size)
        {
            string text = s.Label.Trim();
            Border box = new Border();
            box.Width = box.Height = size;
            box.CornerRadius = new CornerRadius(size / 5);
            box.Background = Program.MakeBrush(s.LabelBack != "" ? s.LabelBack : ColorOf(s));
            TextBlock t = new TextBlock();
            t.Text = TwoLines(text);
            t.FontWeight = FontWeights.Bold;
            t.Foreground = s.LabelFore != "" ? Program.MakeBrush(s.LabelFore) : Brushes.White;
            t.TextAlignment = TextAlignment.Center;
            t.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            t.FontSize = 20;
            t.LineHeight = 21;
            Viewbox fit = new Viewbox();
            fit.Stretch = Stretch.Uniform;
            fit.StretchDirection = StretchDirection.Both;
            fit.Margin = new Thickness(size * (text.Length <= 1 ? 0.22 : 0.12));
            fit.Child = t;
            box.Child = fit;
            return box;
        }

        // 연결이 끊긴 네트워크 경로에서도 시계가 멈추지 않게 따로 읽음
        void LoadIcons()
        {
            DateTime now = DateTime.Now;
            foreach (Shortcut s in cfg.Shortcuts)
            {
                Shortcut item = s;
                string key = IconKey(s), target = Resolve(s.Target);
                string custom = s.Icon != "" ? Path.Combine(Settings.Folder, s.Icon) : null;
                ImageSource have;
                if (icons.TryGetValue(key, out have) && (have != null || Waiting(key, now))) continue;
                if ((custom == null && !SiteIcon.IsWeb(target) && IsUrl(target)) || !loading.Add(key)) continue;
                Thread t = new Thread(delegate()
                {
                    ImageSource found = null;
                    byte[] site = null;
                    try
                    {
                        if (custom != null) found = ShellIcon.FromImage(custom);
                        else if (SiteIcon.IsWeb(target)) site = SiteIcon.Download(target);
                        else found = ShellIcon.FromPath(target);
                    }
                    catch (Exception) { }
                    clock.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        icons[key] = found;
                        loading.Remove(key);
                        if (found != null || site != null) failed.Remove(key);
                        else
                        {
                            Failure f;
                            if (!failed.TryGetValue(key, out f)) { f = new Failure(); failed[key] = f; }
                            f.Count++;
                            f.Retry = DateTime.Now + RetryDelay(f.Count);
                            if (!retryTimer.IsEnabled) retryTimer.Start();
                        }
                        if (site != null) KeepSiteIcon(item, site);
                        if (found != null) { Render(); RefreshEditor(); }
                    }));
                });
                t.SetApartmentState(ApartmentState.STA);
                t.IsBackground = true;
                t.Start();
            }
        }

        // 받은 사이트 아이콘을 저장해 다음부터는 다시 받지 않음
        void KeepSiteIcon(Shortcut s, byte[] data)
        {
            if (s.Icon != "" || !cfg.Shortcuts.Contains(s)) return;
            try { s.Icon = SaveLocal(data, Guid.NewGuid().ToString("N") + ".ico"); }
            catch (IOException) { return; }
            catch (UnauthorizedAccessException) { return; }
            cfg.Dirty = true;
            Render();
        }

        void PickIcon(Shortcut s)
        {
            Microsoft.Win32.OpenFileDialog dlg = new Microsoft.Win32.OpenFileDialog();
            dlg.Title = L.T("아이콘으로 쓸 그림 선택");
            dlg.Filter = L.T("그림|*.png;*.ico;*.jpg;*.jpeg;*.bmp;*.gif|모든 파일|*.*");
            if (dlg.ShowDialog(editor) != true) return;
            try { ShellIcon.FromImage(dlg.FileName); }
            catch (Exception)
            {
                Program.ShowMessage(L.T("이 파일은 그림으로 열 수 없습니다. PNG, ICO, JPG 그림을 선택해 주세요."));
                return;
            }
            string old = s.Icon;
            s.Icon = CopyLocal(dlg.FileName, Guid.NewGuid().ToString("N") + Path.GetExtension(dlg.FileName).ToLowerInvariant());
            DeleteLocal(old);
            Changed();
        }

        // ---------- 편집 창 ----------
        T Find<T>(string name) where T : class { return editor.FindName(name) as T; }

        public void ShowEditor()
        {
            if (editor != null) { editor.Activate(); return; }
            editor = Program.LoadWindow("Shortcuts.xaml");
            HookDrop(editor);

            Find<Button>("AddFile").Click += delegate
            {
                Microsoft.Win32.OpenFileDialog dlg = new Microsoft.Win32.OpenFileDialog();
                dlg.Title = L.T("바로가기로 넣을 프로그램 선택");
                dlg.Filter = L.T("프로그램|*.exe;*.lnk;*.bat;*.cmd;*.appref-ms|모든 파일|*.*");
                dlg.Multiselect = true;
                dlg.DereferenceLinks = false;
                dlg.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms);
                if (dlg.ShowDialog(editor) != true) return;
                AddFiles(dlg.FileNames);
                Changed();
            };
            Find<Button>("AddUrl").Click += delegate
            {
                TextBox url = Find<TextBox>("Url");
                if (url.Text.Trim() == "") return;
                AddUrlText(url.Text);
                url.Text = "";
                Changed();
            };

            Slider size = Find<Slider>("Size"), columns = Find<Slider>("Columns");
            size.ValueChanged += delegate { if (!syncing) { cfg.ShortcutSize = Math.Round(size.Value); OptionChanged(); } };
            columns.ValueChanged += delegate
            {
                if (syncing) return;
                int n = (int)Math.Round(columns.Value);
                if (cfg.Vertical) cfg.ShortcutColumnsVertical = n; else cfg.ShortcutColumns = n;
                OptionChanged();
            };
            NumberBox.Hook(Find<TextBox>("SizeV"), size, null, SyncOptions);
            NumberBox.Hook(Find<TextBox>("ColumnsV"), columns, null, SyncOptions);
            Slider gap = Find<Slider>("Gap"), pad = Find<Slider>("Pad");
            gap.ValueChanged += delegate { if (!syncing) { cfg.ShortcutGap = Math.Round(gap.Value); OptionChanged(); } };
            pad.ValueChanged += delegate { if (!syncing) { cfg.ShortcutPadding = Math.Round(pad.Value); OptionChanged(); } };
            NumberBox.Hook(Find<TextBox>("GapV"), gap, null, SyncOptions);
            NumberBox.Hook(Find<TextBox>("PadV"), pad, null, SyncOptions);
            CheckBox names = Find<CheckBox>("Names"), plus = Find<CheckBox>("Plus");
            names.Click += delegate { cfg.ShortcutNames = names.IsChecked == true; OptionChanged(); };
            plus.Click += delegate { cfg.ShortcutAdd = plus.IsChecked == true; OptionChanged(); };

            editor.Closed += delegate { editor = null; };
            RefreshEditor();
            editor.Show();
            editor.Activate();
        }

        void OptionChanged()
        {
            cfg.ShowShortcuts = true;
            cfg.Dirty = true;
            Render();
            SyncOptions();
        }

        void SyncOptions()
        {
            if (editor == null) return;
            syncing = true;
            try
            {
                Find<Slider>("Size").Value = cfg.ShortcutSize;
                NumberBox.Show(Find<TextBox>("SizeV"), cfg.ShortcutSize.ToString("0"));
                Find<Slider>("Columns").Value = Columns;
                Find<Slider>("Gap").Value = cfg.ShortcutGap;
                NumberBox.Show(Find<TextBox>("GapV"), cfg.ShortcutGap.ToString("0"));
                Find<Slider>("Pad").Value = cfg.ShortcutPadding;
                NumberBox.Show(Find<TextBox>("PadV"), cfg.ShortcutPadding.ToString("0"));
                NumberBox.Show(Find<TextBox>("ColumnsV"), Columns + L.T("개"));
                Find<TextBlock>("ColumnsT").Text = cfg.Vertical ? L.T("한 줄 (세로)") : L.T("한 줄 (가로)");
                Find<CheckBox>("Names").IsChecked = cfg.ShortcutNames;
                Find<CheckBox>("Plus").IsChecked = cfg.ShortcutAdd;
            }
            finally { syncing = false; }
        }

        // 언어를 바꿨을 때 창을 다시 만듦
        public void ReloadEditor()
        {
            if (editor == null) return;
            double x = editor.Left, y = editor.Top;
            editor.Close();
            ShowEditor();
            editor.Left = x; editor.Top = y;
        }

        public void RefreshEditor()
        {
            if (editor == null) return;
            SyncOptions();
            Panel list = Find<Panel>("List");
            list.Children.Clear();
            Find<UIElement>("Empty").Visibility = cfg.Shortcuts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (cfg.Shortcuts.Count > 0)
            {
                TextBlock hint = new TextBlock();
                hint.Text = L.T("아이콘 옆 칸에 글자를 적으면 아이콘 대신 그 글자를 보여 줍니다. 짧을수록 크게 보이고, 비우면 아이콘으로 돌아갑니다.");
                hint.TextWrapping = TextWrapping.Wrap;
                hint.Foreground = Program.MakeBrush("#6B7280");
                hint.Margin = new Thickness(0, 0, 4, 6);
                list.Children.Add(hint);
            }
            for (int n = 0; n < cfg.Shortcuts.Count; n++)
            {
                int index = n;
                Shortcut s = cfg.Shortcuts[index];
                DockPanel row = new DockPanel();
                row.Margin = new Thickness(0, 3, 4, 3);

                StackPanel buttons = new StackPanel();
                buttons.Orientation = Orientation.Horizontal;
                DockPanel.SetDock(buttons, Dock.Right);
                AddRowButton(buttons, "▲", L.T("앞으로"), index > 0, delegate { Swap(index, index - 1); });
                AddRowButton(buttons, "▼", L.T("뒤로"), index < cfg.Shortcuts.Count - 1, delegate { Swap(index, index + 1); });
                AddRowButton(buttons, L.T("아이콘..."), L.T("아이콘 바꾸기"), true, delegate { PickIcon(s); });
                Button colors = AddRowButton(buttons, L.T("색..."), L.T("글자 칸의 바탕 색과 글자 색"), s.Label.Trim() != "", null);
                colors.Click += delegate
                {
                    ContextMenu m = new ContextMenu();
                    AddMenu(m, L.T("바탕 색..."), delegate { string c = PickColor(s.LabelBack != "" ? s.LabelBack : ColorOf(s)); if (c != null) { s.LabelBack = c; LabelChanged(s); } });
                    AddMenu(m, L.T("글자 색..."), delegate { string c = PickColor(s.LabelFore != "" ? s.LabelFore : "#FFFFFF"); if (c != null) { s.LabelFore = c; LabelChanged(s); } });
                    AddMenu(m, L.T("기본 색으로"), delegate { s.LabelBack = ""; s.LabelFore = ""; LabelChanged(s); });
                    m.PlacementTarget = colors;
                    m.IsOpen = true;
                };
                AddRowButton(buttons, L.T("삭제"), null, true, delegate { Remove(s); });
                row.Children.Add(buttons);

                Border icon = new Border();
                icon.Child = IconView(s, 24);
                icon.Margin = new Thickness(0, 0, 8, 0);
                row.Children.Add(icon);

                TextBox label = new TextBox();
                label.Text = s.Label;
                label.Width = 58;
                label.Margin = new Thickness(0, 0, 6, 0);
                label.VerticalContentAlignment = VerticalAlignment.Center;
                label.ToolTip = L.T("아이콘 대신 보일 글자. 비우면 아이콘으로 돌아갑니다.");
                label.TextChanged += delegate { s.Label = label.Text; cfg.Dirty = true; icon.Child = IconView(s, 24); colors.IsEnabled = s.Label.Trim() != ""; Render(); };
                DockPanel.SetDock(label, Dock.Left);
                row.Children.Add(label);

                TextBox name = new TextBox();
                name.Text = s.Name;
                name.ToolTip = Resolve(s.Target);
                name.VerticalContentAlignment = VerticalAlignment.Center;
                name.TextChanged += delegate { s.Name = name.Text; cfg.Dirty = true; Render(); };
                row.Children.Add(name);
                list.Children.Add(row);
            }
        }

        void LabelChanged(Shortcut s)
        {
            cfg.Dirty = true;
            Render();
            RefreshEditor();
        }

        // 윈도우 기본 색 고르기 창. 취소하면 null
        static string PickColor(string current)
        {
            using (System.Windows.Forms.ColorDialog d = new System.Windows.Forms.ColorDialog())
            {
                d.FullOpen = true;
                try
                {
                    Color c = (Color)ColorConverter.ConvertFromString(current);
                    d.Color = System.Drawing.Color.FromArgb(c.R, c.G, c.B);
                }
                catch (FormatException) { }
                if (d.ShowDialog() != System.Windows.Forms.DialogResult.OK) return null;
                return string.Format("#{0:X2}{1:X2}{2:X2}", d.Color.R, d.Color.G, d.Color.B);
            }
        }

        static Button AddRowButton(Panel panel, string text, string tip, bool enabled, Action run)
        {
            Button b = new Button();
            b.Content = text;
            b.ToolTip = tip;
            b.IsEnabled = enabled;
            b.Padding = new Thickness(7, 3, 7, 3);
            b.Margin = new Thickness(5, 0, 0, 0);
            if (run != null) b.Click += delegate { run(); };
            panel.Children.Add(b);
            return b;
        }

        void Swap(int a, int b)
        {
            Shortcut t = cfg.Shortcuts[a];
            cfg.Shortcuts[a] = cfg.Shortcuts[b];
            cfg.Shortcuts[b] = t;
            Changed();
        }
    }
}

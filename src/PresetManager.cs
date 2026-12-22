using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace ClockWidget
{
    // 프리셋 저장, 적용, 관리 창
    class PresetManager
    {
        readonly Settings cfg;
        readonly Func<Dictionary<string, object>> capture;     // 지금 상태(창 위치 포함)
        readonly Action<Preset> apply;
        Window editor;

        public PresetManager(Settings cfg, Func<Dictionary<string, object>> capture, Action<Preset> apply)
        {
            this.cfg = cfg;
            this.capture = capture;
            this.apply = apply;
        }

        T Find<T>(string name) where T : class { return editor.FindName(name) as T; }

        string NextName()
        {
            for (int n = cfg.Presets.Count + 1; ; n++)
            {
                string name = L.T("프리셋") + " " + n;
                if (cfg.Presets.Find(delegate(Preset p) { return p.Name == name; }) == null) return name;
            }
        }

        public void SaveNew() { SaveNew(""); }

        void SaveNew(string name)
        {
            Preset p = new Preset();
            p.Name = name.Trim() != "" ? name.Trim() : NextName();
            p.Data = capture();
            cfg.Presets.Add(p);
            Changed();
        }

        public void Apply(Preset p)
        {
            if (cfg.Presets.Contains(p)) apply(p);
        }

        void Overwrite(Preset p)
        {
            if (!Confirm(string.Format(L.T("'{0}' 프리셋을 현재 상태로 덮어쓸까요?"), p.Name))) return;
            Dictionary<string, object> old = p.Data;
            p.Data = capture();
            cfg.DeleteUnusedFiles(old);
            Changed();
        }

        void Delete(Preset p)
        {
            if (!Confirm(string.Format(L.T("'{0}' 프리셋을 삭제할까요?"), p.Name))) return;
            cfg.Presets.Remove(p);
            cfg.DeleteUnusedFiles(p.Data);
            Changed();
        }

        bool Confirm(string text)
        {
            MessageBoxResult r = editor != null
                ? MessageBox.Show(editor, text, L.T("게이머용 시계 위젯"), MessageBoxButton.YesNo, MessageBoxImage.Question)
                : MessageBox.Show(text, L.T("게이머용 시계 위젯"), MessageBoxButton.YesNo, MessageBoxImage.Question);
            return r == MessageBoxResult.Yes;
        }

        void Swap(int a, int b)
        {
            Preset t = cfg.Presets[a];
            cfg.Presets[a] = cfg.Presets[b];
            cfg.Presets[b] = t;
            Changed();
        }

        void Changed()
        {
            cfg.Dirty = true;
            RefreshEditor();
        }

        // ---------- 편집 창 ----------
        public void ShowEditor()
        {
            if (editor != null) { editor.Activate(); return; }
            editor = Program.LoadWindow("Presets.xaml");
            TextBox name = Find<TextBox>("NewName");
            Find<Button>("Save").Click += delegate
            {
                SaveNew(name.Text);
                name.Text = NextName();
            };
            editor.Closed += delegate { editor = null; };
            name.Text = NextName();
            RefreshEditor();
            editor.Show();
            editor.Activate();
            name.Focus();
            name.SelectAll();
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
            Panel list = Find<Panel>("List");
            list.Children.Clear();
            Find<UIElement>("Empty").Visibility = cfg.Presets.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            for (int n = 0; n < cfg.Presets.Count; n++)
            {
                int index = n;
                Preset p = cfg.Presets[index];
                DockPanel row = new DockPanel();
                row.Margin = new Thickness(0, 3, 4, 3);

                StackPanel buttons = new StackPanel();
                buttons.Orientation = Orientation.Horizontal;
                DockPanel.SetDock(buttons, Dock.Right);
                AddButton(buttons, L.T("적용"), null, true, delegate { Apply(p); });
                AddButton(buttons, L.T("덮어쓰기"), L.T("현재 상태로 덮어쓰기"), true, delegate { Overwrite(p); });
                AddButton(buttons, "▲", L.T("앞으로"), index > 0, delegate { Swap(index, index - 1); });
                AddButton(buttons, "▼", L.T("뒤로"), index < cfg.Presets.Count - 1, delegate { Swap(index, index + 1); });
                AddButton(buttons, L.T("삭제"), null, true, delegate { Delete(p); });
                row.Children.Add(buttons);

                TextBox name = new TextBox();
                name.Text = p.Name;
                name.VerticalContentAlignment = VerticalAlignment.Center;
                name.TextChanged += delegate { p.Name = name.Text; cfg.Dirty = true; };
                row.Children.Add(name);
                list.Children.Add(row);
            }
        }

        static void AddButton(Panel panel, string text, string tip, bool enabled, Action run)
        {
            Button b = new Button();
            b.Content = text;
            b.ToolTip = tip;
            b.IsEnabled = enabled;
            b.Padding = new Thickness(7, 3, 7, 3);
            b.Margin = new Thickness(5, 0, 0, 0);
            b.Click += delegate { run(); };
            panel.Children.Add(b);
        }
    }
}

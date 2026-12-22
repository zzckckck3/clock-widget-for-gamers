using System;
using System.Collections.Generic;
using System.IO;
using System.Media;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace ClockWidget
{
    class AlarmManager
    {
        class Snooze { public DateTime Due; public string Label; }

        readonly Settings cfg;
        readonly List<Snooze> snoozes = new List<Snooze>();
        Window editor, ring;
        TextBlock ringText;
        string ringLabel;
        SoundPlayer player;
        DateTime ringStart;

        Alarm editing;      // 편집 창에서 고치고 있는 알람(없으면 새 알람)

        public event Action Changed;

        // 이보다 늦게 알아챈 알람(절전·최대 절전에서 깨어났을 때 등)은 울리지 않고 넘김
        public static readonly TimeSpan Grace = TimeSpan.FromMinutes(10);

        // 0: 아직 아님, 1: 울림, 2: 너무 늦어 조용히 넘김
        public static int Decide(long due, DateTime now)
        {
            if (due > now.Ticks) return 0;
            return now.Ticks - due <= Grace.Ticks ? 1 : 2;
        }

        // 울렸거나 넘긴 알람: 한 번만 울리는 알람은 끄고, 반복 알람은 다음 시각으로
        static void Advance(Alarm a, DateTime now)
        {
            if (a.Days == 0) a.Enabled = false; else a.Due = a.NextDue(now).Ticks;
        }

        public AlarmManager(Settings cfg)
        {
            this.cfg = cfg;
            // 꺼져 있던 동안 지나간 알람 정리. 조금(Grace 이내) 지난 알람은 첫 Check에서 울림
            DateTime now = DateTime.Now;
            foreach (Alarm a in cfg.Alarms)
                if (a.Enabled && Decide(a.Due, now) == 2) Advance(a, now);
        }

        // 시간대나 시계를 바꿨을 때 켜진 알람의 다음 시각을 지금 기준으로 다시 계산
        public void TimeChanged()
        {
            DateTime now = DateTime.Now;
            bool changed = false;
            foreach (Alarm a in cfg.Alarms)
            {
                if (!a.Enabled) continue;
                long due = a.NextDue(now).Ticks;
                if (due != a.Due) { a.Due = due; changed = true; }
            }
            if (changed) { OnChanged(); RefreshEditor(); }
        }

        void OnChanged()
        {
            cfg.Dirty = true;
            if (Changed != null) Changed();
        }

        public string NextText()
        {
            long next = 0;
            foreach (Alarm a in cfg.Alarms) if (a.Enabled && (next == 0 || a.Due < next)) next = a.Due;
            foreach (Snooze s in snoozes) if (next == 0 || s.Due.Ticks < next) next = s.Due.Ticks;
            if (next == 0) return "";
            DateTime d = new DateTime(next);
            int gap = (d.Date - DateTime.Today).Days;
            string day = gap <= 0 ? L.T("오늘") : gap == 1 ? L.T("내일") : L.Day((int)d.DayOfWeek, true);
            return L.T("알람") + "  " + day + " " + cfg.FormatTime(d, false);
        }

        public void Check(DateTime now)
        {
            bool changed = false;
            foreach (Alarm a in cfg.Alarms.ToArray())
            {
                if (!a.Enabled) continue;
                int what = Decide(a.Due, now);
                if (what == 0) continue;
                DateTime due = new DateTime(a.Due);
                Advance(a, now);
                changed = true;
                if (what == 1) Ring(due, a.Label);
            }
            foreach (Snooze s in snoozes.ToArray())
            {
                int what = Decide(s.Due.Ticks, now);
                if (what == 0) continue;
                snoozes.Remove(s);
                changed = true;
                if (what == 1) Ring(s.Due, s.Label);
            }
            if (changed) { OnChanged(); RefreshEditor(); }
            if (player != null && (now - ringStart).TotalMinutes >= 5) StopSound();
        }

        void Ring(DateTime due, string label)
        {
            if (string.IsNullOrEmpty(label)) label = L.T("알람");
            string line = cfg.FormatTime(due, false) + "  " + label;
            ringStart = DateTime.Now;
            if (player == null)
            {
                try { player = new SoundPlayer(MakeSound()); player.PlayLooping(); }
                catch (Exception) { SystemSounds.Exclamation.Play(); }
            }
            if (ring != null) { ringText.Text += "\n" + line; return; }

            ringLabel = label;
            ring = Program.LoadWindow("Ring.xaml");
            ringText = (TextBlock)ring.FindName("Msg");
            ringText.Text = line;
            ((Button)ring.FindName("Stop")).Click += delegate { ring.Close(); };
            ((Button)ring.FindName("Snooze")).Click += delegate
            {
                Snooze s = new Snooze();
                s.Due = DateTime.Now.AddMinutes(5);
                s.Label = ringLabel;
                snoozes.Add(s);
                OnChanged();
                ring.Close();
            };
            ring.Closed += delegate { StopSound(); ring = null; };
            // 전체 화면 게임이 앞에 있으면 창만 띄우고 포커스는 가져오지 않음
            bool game = GameInFront(ring);
            ring.ShowActivated = !game;
            ring.Show();
            if (!game) ring.Activate();
        }

        // 시계 창(없으면 알람 창 자리) 기준으로 앞쪽 창이 모니터를 꽉 채우는지
        static bool GameInFront(Window ring)
        {
            try
            {
                Window main = Application.Current != null ? Application.Current.MainWindow : null;
                if (main != null && main != ring)
                {
                    IntPtr own = new WindowInteropHelper(main).Handle;
                    if (own != IntPtr.Zero && Fullscreen.Covers(own)) return true;
                }
                IntPtr self = new WindowInteropHelper(ring).EnsureHandle();
                return self != IntPtr.Zero && Fullscreen.Covers(self);
            }
            catch (Exception) { return false; }
        }

        public void StopSound()
        {
            if (player == null) return;
            player.Stop();
            player.Dispose();
            player = null;
        }

        // 알람음(삐삐삐-쉼)을 메모리에서 생성
        static Stream MakeSound()
        {
            const int rate = 22050, count = 22050;
            MemoryStream ms = new MemoryStream();
            BinaryWriter w = new BinaryWriter(ms);
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + count * 2);
            w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16);
            w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(count * 2);
            for (int i = 0; i < count; i++)
            {
                double t = (double)i / rate, p = t % 0.175, v = 0;
                if (t < 0.525 && p < 0.112)
                    v = 15000 * Math.Min(1, Math.Min(p, 0.112 - p) / 0.01) * Math.Sin(2 * Math.PI * 988 * t);
                w.Write((short)v);
            }
            w.Flush();
            ms.Position = 0;
            return ms;
        }

        // ---------- 알람 편집 창 ----------
        public void ShowEditor()
        {
            if (editor != null) { editor.Activate(); return; }
            editor = Program.LoadWindow("Alarm.xaml");
            ComboBox hour = (ComboBox)editor.FindName("Hour");
            ComboBox minute = (ComboBox)editor.FindName("Minute");
            Panel days = (Panel)editor.FindName("Days");
            TextBox label = (TextBox)editor.FindName("Label");

            for (int i = 0; i < 24; i++)
                
            {
                int h = i % 12 == 0 ? 12 : i % 12;
                hour.Items.Add(L.English ? i.ToString("00") + "  (" + h + (i < 12 ? " AM)" : " PM)")
                                         : i.ToString("00") + "시  (" + (i < 12 ? "오전 " : "오후 ") + h + "시)");
            }
            for (int i = 0; i < 60; i++) minute.Items.Add(i.ToString("00") + (L.English ? "" : "분"));
            hour.SelectedIndex = 7;
            minute.SelectedIndex = 0;
            foreach (int d in Settings.WeekOrder)
            {
                ToggleButton b = new ToggleButton();
                b.Content = L.Day(d, false); b.Tag = d; b.Width = 40; b.Height = 32; b.Margin = new Thickness(0, 0, 6, 0);
                days.Children.Add(b);
            }
            editing = null;
            ((Button)editor.FindName("Add")).Click += delegate
            {
                bool isNew = editing == null || !cfg.Alarms.Contains(editing);
                Alarm a = isNew ? new Alarm() : editing;
                a.Hour = hour.SelectedIndex;
                a.Minute = minute.SelectedIndex;
                a.Label = label.Text.Trim();
                a.Days = 0;
                foreach (ToggleButton b in days.Children)
                    if (b.IsChecked == true) a.Days |= 1 << (int)b.Tag;
                if (isNew || a.Enabled) a.Due = a.NextDue(DateTime.Now).Ticks;
                if (isNew) cfg.Alarms.Add(a);
                EndEdit();
                OnChanged();
                RefreshEditor();
            };
            ((Button)editor.FindName("Cancel")).Click += delegate { EndEdit(); RefreshEditor(); };
            editor.Closed += delegate { editor = null; editing = null; };
            RefreshEditor();
            editor.Show();
            editor.Activate();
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

        // 목록의 알람을 위쪽 입력 칸으로 불러와 고치기 시작
        void BeginEdit(Alarm a)
        {
            if (editor == null) return;
            editing = a;
            ((ComboBox)editor.FindName("Hour")).SelectedIndex = Math.Max(0, Math.Min(23, a.Hour));
            ((ComboBox)editor.FindName("Minute")).SelectedIndex = Math.Max(0, Math.Min(59, a.Minute));
            foreach (ToggleButton b in ((Panel)editor.FindName("Days")).Children)
                b.IsChecked = (a.Days & (1 << (int)b.Tag)) != 0;
            TextBox label = (TextBox)editor.FindName("Label");
            label.Text = a.Label;
            ShowEditMode(true);
            RefreshEditor();
            label.Focus();
            label.SelectAll();
        }

        // 입력 칸을 비우고 새 알람 추가 상태로 되돌림
        void EndEdit()
        {
            editing = null;
            if (editor == null) return;
            foreach (ToggleButton b in ((Panel)editor.FindName("Days")).Children) b.IsChecked = false;
            ((TextBox)editor.FindName("Label")).Text = "";
            ShowEditMode(false);
        }

        void ShowEditMode(bool on)
        {
            ((TextBlock)editor.FindName("Heading")).Text = L.T(on ? "알람 수정" : "새 알람");
            ((Button)editor.FindName("Add")).Content = L.T(on ? "수정 저장" : "추가");
            ((UIElement)editor.FindName("Cancel")).Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        }

        public void RefreshEditor()
        {
            if (editor == null) return;
            if (editing != null && !cfg.Alarms.Contains(editing)) EndEdit();
            Panel list = (Panel)editor.FindName("List");
            list.Children.Clear();
            ((UIElement)editor.FindName("Empty")).Visibility = cfg.Alarms.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            List<Alarm> sorted = new List<Alarm>(cfg.Alarms);
            sorted.Sort(delegate(Alarm a, Alarm b) { return (a.Hour * 60 + a.Minute).CompareTo(b.Hour * 60 + b.Minute); });
            foreach (Alarm item in sorted)
            {
                Alarm a = item;
                Button del = new Button();
                del.Content = L.T("삭제");
                del.Padding = new Thickness(10, 3, 10, 3);
                DockPanel.SetDock(del, Dock.Right);
                del.Click += delegate { cfg.Alarms.Remove(a); OnChanged(); RefreshEditor(); };

                Button edit = new Button();
                edit.Content = L.T("수정");
                edit.Padding = new Thickness(10, 3, 10, 3);
                edit.Margin = new Thickness(0, 0, 6, 0);
                DockPanel.SetDock(edit, Dock.Right);
                edit.Click += delegate { BeginEdit(a); };

                CheckBox check = new CheckBox();
                check.VerticalAlignment = VerticalAlignment.Center;
                check.Margin = new Thickness(0, 0, 6, 0);
                check.IsChecked = a.Enabled;
                check.Click += delegate
                {
                    a.Enabled = check.IsChecked == true;
                    if (a.Enabled) a.Due = a.NextDue(DateTime.Now).Ticks;
                    OnChanged();
                };

                // 글자를 두 번 누르면 수정
                TextBlock text = new TextBlock();
                text.TextTrimming = TextTrimming.CharacterEllipsis;
                text.VerticalAlignment = VerticalAlignment.Center;
                text.Background = Brushes.Transparent;
                text.Text = cfg.FormatTime(DateTime.Today.AddHours(a.Hour).AddMinutes(a.Minute), false) + "   " + a.DaysText + "   " + a.Label;
                text.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e)
                {
                    if (e.ClickCount == 2) { BeginEdit(a); e.Handled = true; }
                };

                DockPanel row = new DockPanel();
                row.Margin = new Thickness(0, 4, 0, 4);
                if (a == editing)
                {
                    row.Background = Program.MakeBrush("#E8EEFB");
                    text.FontWeight = FontWeights.SemiBold;
                }
                row.Children.Add(del);
                row.Children.Add(edit);
                row.Children.Add(check);
                row.Children.Add(text);
                list.Children.Add(row);
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Media;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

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

        public event Action Changed;

        public AlarmManager(Settings cfg)
        {
            this.cfg = cfg;
            // 꺼져 있던 동안 지나간 알람 정리
            DateTime now = DateTime.Now;
            foreach (Alarm a in cfg.Alarms)
            {
                if (!a.Enabled || a.Due > now.Ticks) continue;
                if (a.Days == 0) a.Enabled = false; else a.Due = a.NextDue(now).Ticks;
            }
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
                if (!a.Enabled || a.Due > now.Ticks) continue;
                DateTime due = new DateTime(a.Due);
                if (a.Days == 0) a.Enabled = false; else a.Due = a.NextDue(now).Ticks;
                changed = true;
                Ring(due, a.Label);
            }
            foreach (Snooze s in snoozes.ToArray())
            {
                if (s.Due > now) continue;
                snoozes.Remove(s);
                changed = true;
                Ring(s.Due, s.Label);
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
            ring.Show();
            ring.Activate();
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
            ((Button)editor.FindName("Add")).Click += delegate
            {
                Alarm a = new Alarm();
                a.Hour = hour.SelectedIndex;
                a.Minute = minute.SelectedIndex;
                a.Label = label.Text.Trim();
                foreach (ToggleButton b in days.Children)
                {
                    if (b.IsChecked == true) a.Days |= 1 << (int)b.Tag;
                    b.IsChecked = false;
                }
                a.Due = a.NextDue(DateTime.Now).Ticks;
                cfg.Alarms.Add(a);
                label.Text = "";
                OnChanged();
                RefreshEditor();
            };
            editor.Closed += delegate { editor = null; };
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

        public void RefreshEditor()
        {
            if (editor == null) return;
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

                TextBlock text = new TextBlock();
                text.TextTrimming = TextTrimming.CharacterEllipsis;
                text.Text = cfg.FormatTime(DateTime.Today.AddHours(a.Hour).AddMinutes(a.Minute), false) + "   " + a.DaysText + "   " + a.Label;
                CheckBox check = new CheckBox();
                check.VerticalContentAlignment = VerticalAlignment.Center;
                check.VerticalAlignment = VerticalAlignment.Center;
                check.IsChecked = a.Enabled;
                check.Content = text;
                check.Click += delegate
                {
                    a.Enabled = check.IsChecked == true;
                    if (a.Enabled) a.Due = a.NextDue(DateTime.Now).Ticks;
                    OnChanged();
                };

                DockPanel row = new DockPanel();
                row.Margin = new Thickness(0, 4, 0, 4);
                row.Children.Add(del);
                row.Children.Add(check);
                list.Children.Add(row);
            }
        }
    }
}

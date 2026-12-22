using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ClockWidget
{
    // 색상·배경 설정 창
    class StyleEditor
    {
        // 이름, 바탕색, 어울리는 글자색
        static readonly string[][] Pastels =
        {
            new string[] { "벚꽃", "#FFD6E0", "#7A3B4E" }, new string[] { "살구", "#FFDFC8", "#7A4A2B" },
            new string[] { "레몬", "#FFF4BD", "#665514" }, new string[] { "연두", "#DDF2C4", "#3F5E24" },
            new string[] { "민트", "#C9F2E0", "#1F5C49" }, new string[] { "바다", "#BFE6E6", "#1D565A" },
            new string[] { "하늘", "#CBE7FB", "#25506F" }, new string[] { "라벤더", "#DDD3F7", "#4B3B7A" },
            new string[] { "라일락", "#F0D3F2", "#6B3870" }, new string[] { "크림", "#FFF8E7", "#5C4B36" },
            new string[] { "안개", "#DCE3EC", "#3A4657" }, new string[] { "모카", "#E9DACB", "#5A4030" }
        };

        const string FlatButton =
            "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'>" +
            "<Border CornerRadius='6' Background='{TemplateBinding Background}' BorderBrush='#C5C9D3' BorderThickness='1'>" +
            "<ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border></ControlTemplate>";

        readonly Settings cfg;
        readonly Action colorsChanged, photoChanged;
        Window win;
        bool editText, syncing;

        public StyleEditor(Settings cfg, Action colorsChanged, Action photoChanged)
        {
            this.cfg = cfg;
            this.colorsChanged = colorsChanged;
            this.photoChanged = photoChanged;
        }

        T Find<T>(string name) where T : class { return win.FindName(name) as T; }

        string Target
        {
            get { return editText ? cfg.TextColor : cfg.BackColor; }
            set { if (editText) cfg.TextColor = value; else cfg.BackColor = value; }
        }

        void Apply(Action notify)
        {
            cfg.Dirty = true;
            notify();
            Sync();
        }

        void SetTarget(string hex) { Target = hex.ToUpperInvariant(); Apply(colorsChanged); }

        // 설정 값을 화면에 반영
        void Sync()
        {
            if (win == null) return;
            syncing = true;
            try
            {
                Color c = (Color)ColorConverter.ConvertFromString(Target);
                SetChannel("R", c.R); SetChannel("G", c.G); SetChannel("B", c.B);
                Find<TextBox>("Hex").Text = Target;
                Find<Border>("Preview").Background = Program.MakeBrush(Target);
                Find<Slider>("Trans").Value = cfg.Transparency;
                Find<TextBlock>("TransV").Text = cfg.Transparency.ToString("0") + "%";
                Find<Slider>("Tint").Value = cfg.PhotoTint;
                Find<TextBlock>("TintV").Text = cfg.PhotoTint.ToString("0") + "%";
                Find<UIElement>("TintRow").IsEnabled = cfg.Photo != "";
                Find<Button>("PhotoClear").IsEnabled = cfg.Photo != "";
            }
            finally { syncing = false; }
        }

        void SetChannel(string name, byte value)
        {
            Find<Slider>("S" + name).Value = value;
            Find<TextBox>("V" + name).Text = value.ToString();
        }

        int Channel(string name) { return (int)Math.Round(Find<Slider>("S" + name).Value); }

        public void Show()
        {
            if (win != null) { win.Activate(); return; }
            win = Program.LoadWindow("Style.xaml");
            editText = false;

            ControlTemplate flat = (ControlTemplate)XamlReader.Parse(FlatButton);
            foreach (string[] item in Pastels)
            {
                string[] p = item;
                Button b = new Button();
                b.Template = flat; b.Content = p[0]; b.Height = 36; b.Margin = new Thickness(3); b.Cursor = Cursors.Hand;
                b.Background = Program.MakeBrush(p[1]);
                b.Foreground = Program.MakeBrush(p[2]);
                b.Click += delegate { cfg.BackColor = p[1]; cfg.TextColor = p[2]; Apply(colorsChanged); };
                Find<Panel>("Combos").Children.Add(b);
                AddSwatch(flat, p[1]);
            }
            foreach (string hex in new string[] { "#FFFFFF", "#3A3F4B", "#000000" }) AddSwatch(flat, hex);

            Find<RadioButton>("PickBack").Checked += delegate { editText = false; Sync(); };
            Find<RadioButton>("PickText").Checked += delegate { editText = true; Sync(); };
            foreach (string item in new string[] { "R", "G", "B" })
            {
                string name = item;
                TextBox box = Find<TextBox>("V" + name);
                Find<Slider>("S" + name).ValueChanged += delegate
                {
                    if (!syncing) SetTarget(string.Format("#{0:X2}{1:X2}{2:X2}", Channel("R"), Channel("G"), Channel("B")));
                };
                box.LostKeyboardFocus += delegate
                {
                    if (win == null) return;
                    int n;
                    if (int.TryParse(box.Text, out n)) Find<Slider>("S" + name).Value = Math.Min(255, Math.Max(0, n));
                    Sync();
                };
            }
            TextBox hexBox = Find<TextBox>("Hex");
            hexBox.LostKeyboardFocus += delegate
            {
                if (win == null) return;
                string t = "#" + hexBox.Text.Trim().TrimStart('#');
                if (Regex.IsMatch(t, "^#[0-9A-Fa-f]{6}$")) SetTarget(t); else Sync();
            };
            // Enter 키로 숫자와 색상 코드 적용
            win.PreviewKeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Return && e.OriginalSource is TextBox) Keyboard.ClearFocus(); };

            Slider trans = Find<Slider>("Trans"), tint = Find<Slider>("Tint");
            trans.ValueChanged += delegate { if (!syncing) { cfg.Transparency = Math.Round(trans.Value); Apply(colorsChanged); } };
            tint.ValueChanged += delegate { if (!syncing) { cfg.PhotoTint = Math.Round(tint.Value); Apply(colorsChanged); } };
            Find<Button>("PhotoPick").Click += delegate { PickPhoto(); };
            Find<Button>("PhotoClear").Click += delegate { cfg.Photo = ""; Apply(photoChanged); };

            win.Closed += delegate { win = null; };
            Sync();
            win.Show();
            win.Activate();
        }

        void AddSwatch(ControlTemplate flat, string hex)
        {
            Button b = new Button();
            b.Template = flat; b.Height = 22; b.Margin = new Thickness(2); b.Cursor = Cursors.Hand; b.ToolTip = hex;
            b.Background = Program.MakeBrush(hex);
            b.Click += delegate { SetTarget(hex); };
            Find<Panel>("Swatches").Children.Add(b);
        }

        void PickPhoto()
        {
            Microsoft.Win32.OpenFileDialog dlg = new Microsoft.Win32.OpenFileDialog();
            dlg.Title = "바탕에 넣을 사진 선택";
            dlg.Filter = "사진|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff;*.webp;*.heic|모든 파일|*.*";
            if (dlg.ShowDialog(win) != true) return;
            try { ReadPhoto(dlg.FileName); }
            catch (Exception)
            {
                Program.ShowMessage("이 파일은 사진으로 열 수 없습니다. JPG, PNG, BMP 사진을 선택해 주세요.");
                return;
            }
            // 원본을 옮기거나 지워도 유지되도록 복사해 둠
            Directory.CreateDirectory(Settings.Folder);
            string name = "background" + Path.GetExtension(dlg.FileName).ToLowerInvariant();
            File.WriteAllBytes(Path.Combine(Settings.Folder, name), File.ReadAllBytes(dlg.FileName));
            cfg.Photo = name;
            Apply(photoChanged);
        }

        public static BitmapSource ReadPhoto(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            double angle = 0;
            try
            {
                // 휴대폰 사진의 회전 정보
                BitmapFrame frame = BitmapFrame.Create(new MemoryStream(bytes), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                BitmapMetadata meta = frame.Metadata as BitmapMetadata;
                object o = meta == null ? null : meta.GetQuery("/app1/ifd/{ushort=274}");
                int v = o == null ? 1 : Convert.ToInt32(o);
                angle = v == 3 ? 180 : v == 6 ? 90 : v == 8 ? 270 : 0;
            }
            catch (Exception) { }

            BitmapImage img = new BitmapImage();
            img.BeginInit();
            img.CacheOption = BitmapCacheOption.OnLoad;
            img.StreamSource = new MemoryStream(bytes);
            img.DecodePixelWidth = 1400;
            img.EndInit();
            if (angle == 0) return img;
            return new TransformedBitmap(img, new RotateTransform(angle));
        }
    }
}

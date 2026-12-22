using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ClockWidget
{
    // 파일, 폴더, 바로가기의 아이콘을 읽음
    static class ShellIcon
    {
        const int IconPixels = 128;

        [StructLayout(LayoutKind.Sequential)]
        struct SIZE { public int Width, Height; }

        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory
        {
            [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr bitmap);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct BITMAP { public int Type, Width, Height, WidthBytes; public short Planes, BitsPixel; public IntPtr Bits; }

        [StructLayout(LayoutKind.Sequential)]
        struct BITMAPINFOHEADER
        {
            public int Size, Width, Height; public short Planes, BitCount;
            public int Compression, SizeImage, XPels, YPels, ClrUsed, ClrImportant;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(string path, IntPtr context, ref Guid iid,
            [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);
        [DllImport("gdi32.dll", EntryPoint = "GetObjectW")] static extern int GetObject(IntPtr h, int size, out BITMAP b);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hWnd, IntPtr hdc);
        [DllImport("gdi32.dll")]
        static extern int GetDIBits(IntPtr hdc, IntPtr bitmap, uint start, uint lines, byte[] bits, ref BITMAPINFOHEADER info, uint usage);

        public static ImageSource FromPath(string path)
        {
            if (!File.Exists(path) && !Directory.Exists(path)) return null;
            try { return FromShell(path); }
            catch (Exception) { }
            try
            {
                using (System.Drawing.Icon icon = System.Drawing.Icon.ExtractAssociatedIcon(path))
                {
                    BitmapSource b = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    b.Freeze();
                    return b;
                }
            }
            catch (Exception) { return null; }
        }

        static ImageSource FromShell(string path)
        {
            Guid iid = typeof(IShellItemImageFactory).GUID;
            IShellItemImageFactory factory;
            SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out factory);
            IntPtr bitmap = IntPtr.Zero;
            try
            {
                SIZE size;
                size.Width = size.Height = IconPixels;
                const int iconOnly = 4;
                Marshal.ThrowExceptionForHR(factory.GetImage(size, iconOnly, out bitmap));
                return ReadBitmap(bitmap);
            }
            finally
            {
                if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
                Marshal.ReleaseComObject(factory);
            }
        }

        // WPF 기본 변환은 투명도를 버리므로 픽셀을 직접 읽음
        static BitmapSource ReadBitmap(IntPtr bitmap)
        {
            BITMAP info;
            if (GetObject(bitmap, Marshal.SizeOf(typeof(BITMAP)), out info) == 0) throw new InvalidOperationException();
            BITMAPINFOHEADER head = new BITMAPINFOHEADER();
            head.Size = Marshal.SizeOf(typeof(BITMAPINFOHEADER));
            head.Width = info.Width;
            head.Height = -info.Height;     // 위에서 아래 순서
            head.Planes = 1;
            head.BitCount = 32;
            byte[] pixels = new byte[info.Width * info.Height * 4];
            IntPtr dc = GetDC(IntPtr.Zero);
            try
            {
                if (GetDIBits(dc, bitmap, 0, (uint)info.Height, pixels, ref head, 0) == 0) throw new InvalidOperationException();
            }
            finally { ReleaseDC(IntPtr.Zero, dc); }

            // 빈 그림이면 다른 방법으로 읽게 함
            if (info.Width < 16 || Array.TrueForAll(pixels, delegate(byte v) { return v == 0; })) throw new InvalidOperationException();
            bool alpha = false;
            for (int i = 3; i < pixels.Length && !alpha; i += 4) alpha = pixels[i] != 0;
            BitmapSource b = BitmapSource.Create(info.Width, info.Height, 96, 96,
                alpha ? PixelFormats.Pbgra32 : PixelFormats.Bgr32, null, pixels, info.Width * 4);
            b.Freeze();
            return b;
        }

        // 직접 고른 그림(ico는 가장 큰 크기 사용)
        public static ImageSource FromImage(string path) { return FromImage(File.ReadAllBytes(path)); }

        public static ImageSource FromImage(byte[] data)
        {
            BitmapDecoder decoder = BitmapDecoder.Create(new MemoryStream(data),
                BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            BitmapSource best = decoder.Frames[0];
            foreach (BitmapFrame f in decoder.Frames) if (f.PixelWidth > best.PixelWidth) best = f;
            int longest = Math.Max(best.PixelWidth, best.PixelHeight);
            if (longest > 256) best = new CachedBitmap(
                new TransformedBitmap(best, new ScaleTransform(256.0 / longest, 256.0 / longest)),
                BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            best.Freeze();
            return best;
        }
    }
}

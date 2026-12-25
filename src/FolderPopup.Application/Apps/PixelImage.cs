using System;

namespace FolderPopup.Application
{
    /// <summary>Картинка BGRA с обычной (не умноженной) прозрачностью и простые операции над ней.</summary>
    public sealed class PixelImage
    {
        public PixelImage(int width, int height, byte[] bgra)
        {
            if (width <= 0 || height <= 0 || bgra.Length != width * height * 4) throw new ArgumentException("bad image size");
            Width = width; Height = height; Bgra = bgra;
        }

        public int Width { get; }
        public int Height { get; }
        public byte[] Bgra { get; }

        byte Alpha(int x, int y) => Bgra[(y * Width + x) * 4 + 3];

        /// <summary>Границы видимой части; false — картинка пустая.</summary>
        public bool TryBounds(out int left, out int top, out int width, out int height)
        {
            int minX = Width, minY = Height, maxX = -1, maxY = -1;
            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                    if (Alpha(x, y) > 16)
                    {
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
            left = minX; top = minY; width = maxX - minX + 1; height = maxY - minY + 1;
            return maxX >= 0;
        }

        /// <summary>
        /// Оболочка рисует крошечный значок в центре пустой картинки с тонкой полупрозрачной рамкой.
        /// Если это так, рамка стирается. Обычные значки не меняются.
        /// </summary>
        public bool StripShellFrame()
        {
            int side = Math.Min(Width, Height);
            if (side < 64) return false;
            const int frame = 6;
            // рамка: по середине каждой стороны у самого края есть полупрозрачные пиксели, непрозрачных нет
            foreach (var (x0, y0, dx, dy) in new[] { (0, Height / 2, 1, 0), (Width - 1, Height / 2, -1, 0), (Width / 2, 0, 0, 1), (Width / 2, Height - 1, 0, -1) })
            {
                bool seen = false;
                for (int d = 0; d < frame; d++)
                {
                    var a = Alpha(x0 + dx * d, y0 + dy * d);
                    if (a >= 160) return false;
                    if (a > 16) seen = true;
                }
                if (!seen) return false;
                // сразу за рамкой пусто
                for (int d = frame + 2; d < side / 8; d++)
                    if (Alpha(x0 + dx * d, y0 + dy * d) > 16) return false;
            }
            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                    if (x < frame || y < frame || x >= Width - frame || y >= Height - frame)
                        Array.Clear(Bgra, (y * Width + x) * 4, 4);
            return true;
        }

        /// <summary>Одноцветный белый значок на прозрачном фоне: на светлой теме он не виден без плашки.</summary>
        public bool IsWhiteGlyph()
        {
            int visible = 0, white = 0, clear = 0;
            for (int i = 0; i < Bgra.Length; i += 4)
            {
                if (Bgra[i + 3] <= 16) { clear++; continue; }
                if (Bgra[i + 3] < 128) continue;
                visible++;
                if (Bgra[i] >= 225 && Bgra[i + 1] >= 225 && Bgra[i + 2] >= 225) white++;
            }
            return visible > 0 && clear > Width * Height / 4 && white >= visible * 97 / 100;
        }

        /// <summary>Отпечаток для сравнения с заглушками Windows.</summary>
        public string Fingerprint()
        {
            using var sha = System.Security.Cryptography.SHA1.Create();
            return Width + "x" + Height + ":" + Convert.ToHexString(sha.ComputeHash(Bgra));
        }
    }
}

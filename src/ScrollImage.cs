using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;

namespace NormalScissors
{
    internal sealed class ScrollImage : IDisposable
    {
        internal enum SampleResult { Same, Added, Shifted, NoMatch, Full }

        private readonly ImageTiles tiles;
        private readonly Rectangle alignmentArea;
        private readonly int frameHeight;
        private RowFingerprints previous;
        private int frameTop;
        private int top;
        private int bottom;

        public int Width { get { return tiles.Width; } }
        public int Height { get { return bottom - top; } }
        public int Travel { get { return Height - frameHeight; } }

        public ScrollImage(Bitmap initial)
            : this(initial, new Rectangle(0, 0, initial.Width, initial.Height)) { }

        public ScrollImage(Bitmap initial, Rectangle alignmentArea)
        {
            this.alignmentArea = alignmentArea;
            frameHeight = initial.Height;
            previous = new RowFingerprints(initial, alignmentArea);
            tiles = new ImageTiles(initial.Width);
            bottom = initial.Height;
            try { tiles.Write(initial, 0, 0, initial.Height); }
            catch { tiles.Dispose(); throw; }
        }

        public SampleResult Sample(Bitmap image, int direction)
        {
            var current = new RowFingerprints(image, alignmentArea);
            if (previous.LooksUnchanged(current, 0)) return SampleResult.Same;
            int seam;
            int shift = previous.FindShift(current, direction, out seam);
            if (shift == 0)
                return previous.LooksUnchanged(current, Math.Max(1, alignmentArea.Height / 45))
                    ? SampleResult.Same : SampleResult.NoMatch;
            seam += alignmentArea.Top;

            int newTop = frameTop + shift;
            int newBottom = newTop + image.Height;
            int newHeight = Math.Max(bottom, newBottom) - Math.Min(top, newTop);
            if (newHeight > 30000 || (long)newHeight * Width > 48000000)
                return SampleResult.Full;

            SampleResult result = SampleResult.Shifted;
            if (newBottom > bottom)
            {
                int firstRow = Math.Min(seam, bottom - newTop);
                tiles.Write(image, firstRow, newTop + firstRow, image.Height - firstRow);
                bottom = newBottom;
                result = SampleResult.Added;
            }
            if (newTop < top)
            {
                int rows = Math.Max(seam, top - newTop);
                tiles.Write(image, 0, newTop, rows);
                top = newTop;
                result = SampleResult.Added;
            }
            previous = current;
            frameTop = newTop;
            return result;
        }

        public Bitmap Finish()
        {
            return Finish(new Rectangle(0, 0, Width, frameHeight));
        }

        public Bitmap Finish(Rectangle crop)
        {
            return tiles.Render(crop.Left, crop.Width, top + crop.Top, bottom - (frameHeight - crop.Bottom));
        }

        public void Dispose()
        {
            tiles.Dispose();
        }

        private sealed class ImageTiles : IDisposable
        {
            private const int RowsPerTile = 256;
            private readonly Dictionary<int, Bitmap> images = new Dictionary<int, Bitmap>();
            public readonly int Width;

            public ImageTiles(int width) { Width = width; }

            public void Write(Bitmap source, int sourceRow, int destinationRow, int count)
            {
                while (count > 0)
                {
                    int tileStart = destinationRow & ~(RowsPerTile - 1);
                    int tileRow = destinationRow - tileStart;
                    int rows = Math.Min(count, RowsPerTile - tileRow);
                    Bitmap tile;
                    if (!images.TryGetValue(tileStart, out tile))
                    {
                        tile = new Bitmap(Width, RowsPerTile, PixelFormat.Format32bppRgb);
                        images.Add(tileStart, tile);
                    }
                    using (var graphics = Graphics.FromImage(tile))
                    {
                        graphics.CompositingMode = CompositingMode.SourceCopy;
                        graphics.DrawImage(source, new Rectangle(0, tileRow, Width, rows),
                            new Rectangle(0, sourceRow, Width, rows), GraphicsUnit.Pixel);
                    }
                    sourceRow += rows;
                    destinationRow += rows;
                    count -= rows;
                }
            }

            public Bitmap Render(int left, int width, int top, int bottom)
            {
                var result = new Bitmap(width, bottom - top, PixelFormat.Format32bppRgb);
                try
                {
                    using (var graphics = Graphics.FromImage(result))
                    {
                        graphics.CompositingMode = CompositingMode.SourceCopy;
                        for (int row = top; row < bottom;)
                        {
                            int tileStart = row & ~(RowsPerTile - 1);
                            int tileRow = row - tileStart;
                            int rows = Math.Min(bottom - row, RowsPerTile - tileRow);
                            graphics.DrawImage(images[tileStart], new Rectangle(0, row - top, width, rows),
                                new Rectangle(left, tileRow, width, rows), GraphicsUnit.Pixel);
                            row += rows;
                        }
                    }
                    return result;
                }
                catch { result.Dispose(); throw; }
            }

            public void Dispose()
            {
                foreach (Bitmap image in images.Values) image.Dispose();
                images.Clear();
            }
        }
    }

    internal sealed class RowFingerprints
    {
        private const int Bands = 3;
        private readonly int height;
        private readonly uint[][] hashes = new uint[Bands][];

        public unsafe RowFingerprints(Bitmap image, Rectangle area)
        {
            height = area.Height;
            var data = image.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            try
            {
                for (int band = 0; band < Bands; band++)
                {
                    var values = hashes[band] = new uint[height];
                    int left = area.Width * band / Bands;
                    int right = area.Width * (band + 1) / Bands;
                    int step = Math.Max(1, (right - left) / 96);
                    for (int y = 0; y < height; y++)
                    {
                        var pixels = (uint*)((byte*)data.Scan0 + y * data.Stride);
                        uint value = 2166136261;
                        for (int x = left; x < right; x += step)
                            value = unchecked((value ^ (pixels[x] & 0x00FFFFFF)) * 16777619);
                        values[y] = value;
                    }
                }
            }
            finally { image.UnlockBits(data); }
        }

        public bool LooksUnchanged(RowFingerprints current, int tolerance)
        {
            for (int band = 0; band < Bands; band++)
            {
                int differences = 0;
                for (int row = 0; row < height; row++)
                    if (hashes[band][row] != current.hashes[band][row] && ++differences > tolerance)
                        return false;
            }
            return true;
        }

        private bool FixedRow(RowFingerprints current, int row)
        {
            for (int band = 0; band < Bands; band++)
                if (hashes[band][row] != current.hashes[band][row]) return false;
            return true;
        }

        public int FindShift(RowFingerprints current, int direction, out int seam)
        {
            seam = 0;
            int bestShift = 0;
            int bestScore = 0;
            int bestAnchors = 0;
            int maxShift = height - Math.Max(20, height / 10);
            var votes = new int[2 * maxShift + 1];
            var anchors = new int[votes.Length];

            for (int band = 0; band < Bands; band++)
            {
                uint[] before = hashes[band];
                uint[] after = current.hashes[band];
                var rowIndex = new Dictionary<uint, List<int>>();
                for (int row = 1; row < height - 1; row++)
                {
                    uint key = before[row];
                    if (key == before[row - 1] && key == before[row + 1]) continue;
                    List<int> positions;
                    if (!rowIndex.TryGetValue(key, out positions))
                    {
                        positions = new List<int>();
                        rowIndex.Add(key, positions);
                    }
                    if (positions.Count <= 12) positions.Add(row);
                }
                // A rare row (a name or a number) is better evidence than a repeated status column.
                var seen = new HashSet<uint>();
                var repeated = new HashSet<uint>();
                for (int row = 1; row < height - 1; row++)
                    if (!seen.Add(after[row])) repeated.Add(after[row]);
                for (int row = 1; row < height - 1; row++)
                {
                    uint key = after[row];
                    if (key == after[row - 1] && key == after[row + 1]) continue;
                    List<int> positions;
                    if (!rowIndex.TryGetValue(key, out positions) || positions.Count > 12) continue;
                    foreach (int previousRow in positions)
                    {
                        int shift = previousRow - row;
                        if (shift == 0 || Math.Abs(shift) > maxShift) continue;
                        votes[shift + maxShift]++;
                        if (positions.Count == 1 && !repeated.Contains(key)) anchors[shift + maxShift]++;
                    }
                }
            }

            var candidates = Enumerable.Range(-maxShift, votes.Length)
                .Where(shift => votes[shift + maxShift] >= 3)
                .OrderByDescending(shift => anchors[shift + maxShift] >= 3 ? anchors[shift + maxShift] : 0)
                .ThenByDescending(shift => votes[shift + maxShift] * (Math.Sign(shift) == direction ? 5 : 4))
                .Take(12);

            // A sticky header or footer must not count against the moving overlap.
            int first = 0, last = height;
            while (first < height / 3 && FixedRow(current, first)) first++;
            while (last > height * 2 / 3 && FixedRow(current, last - 1)) last--;
            foreach (int shift in candidates)
            {
                int start = first + Math.Max(0, -shift);
                int end = last - Math.Max(0, shift);
                int overlap = end - start;
                if (overlap < 20) continue;
                int midpoint = start + overlap / 2;
                int candidateSeam = -1;
                int improvement = 0;
                for (int band = 0; band < Bands; band++)
                {
                    int moving = 0;
                    int stationary = 0;
                    int matchedRow = -1;
                    uint[] before = hashes[band];
                    uint[] after = current.hashes[band];
                    for (int row = start; row < end; row++)
                    {
                        if (before[row] == after[row]) stationary++;
                        if (before[row + shift] != after[row]) continue;
                        moving++;
                        if (matchedRow < 0 || Math.Abs(row - midpoint) < Math.Abs(matchedRow - midpoint))
                            matchedRow = row;
                    }
                    if (moving * 5 < overlap * 3 || moving - stationary < Math.Max(4, overlap / 24))
                        continue;
                    improvement += moving - stationary;
                    if (candidateSeam < 0 || Math.Abs(matchedRow - midpoint) < Math.Abs(candidateSeam - midpoint))
                        candidateSeam = matchedRow;
                }
                if (candidateSeam < 0) continue;
                int score = (improvement + votes[shift + maxShift]) * (Math.Sign(shift) == direction ? 5 : 4);
                int evidence = anchors[shift + maxShift];
                if (evidence < 3) evidence = 0;
                if (evidence < bestAnchors || (evidence == bestAnchors && score <= bestScore)) continue;
                bestAnchors = evidence;
                bestScore = score;
                bestShift = shift;
                seam = candidateSeam;
            }
            return bestShift;
        }
    }
}

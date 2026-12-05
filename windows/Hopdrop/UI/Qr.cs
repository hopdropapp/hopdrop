using System.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using XPath = Microsoft.UI.Xaml.Shapes.Path;

namespace Hopdrop.UI;

/// <summary>
/// A small QR code encoder: byte mode, error correction level M, the smallest
/// version that fits. Follows the structure of Project Nayuki's reference
/// implementation (MIT).
/// </summary>
public sealed class Qr
{
    public int Size { get; }
    private readonly bool[,] _modules;
    private readonly bool[,] _function;

    public bool this[int x, int y] => _modules[y, x];

    private static readonly int[] EccPerBlockM =
        [-1, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24, 28, 28, 26, 26, 26, 26, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28];
    private static readonly int[] BlocksM =
        [-1, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5, 5, 8, 9, 9, 10, 10, 11, 13, 14, 16, 17, 17, 18, 20, 21, 23, 25, 26, 28, 29, 31, 33, 35, 37, 38, 40, 43, 45, 47, 49];

    public static Qr Encode(string text)
    {
        var data = Encoding.UTF8.GetBytes(text);
        for (int ver = 1; ver <= 40; ver++)
        {
            var capacityBits = DataCodewords(ver) * 8;
            var countBits = ver <= 9 ? 8 : 16;
            if (4 + countBits + data.Length * 8 <= capacityBits) return new Qr(ver, data);
        }
        throw new ArgumentException("too long for a QR code");
    }

    private Qr(int ver, byte[] data)
    {
        Size = ver * 4 + 17;
        _modules = new bool[Size, Size];
        _function = new bool[Size, Size];
        DrawFunctionPatterns(ver);
        var codewords = AddEcc(ver, Bits(ver, data));
        DrawCodewords(codewords);

        // Pick the mask with the lowest penalty.
        int best = 0;
        long bestPenalty = long.MaxValue;
        for (int m = 0; m < 8; m++)
        {
            ApplyMask(m);
            DrawFormat(m);
            var p = Penalty();
            if (p < bestPenalty) { best = m; bestPenalty = p; }
            ApplyMask(m);
        }
        ApplyMask(best);
        DrawFormat(best);
    }

    // ---- data ----

    private static int RawModules(int ver)
    {
        var r = (16 * ver + 128) * ver + 64;
        if (ver >= 2)
        {
            var n = ver / 7 + 2;
            r -= (25 * n - 10) * n - 55;
            if (ver >= 7) r -= 36;
        }
        return r;
    }

    private static int DataCodewords(int ver) => RawModules(ver) / 8 - EccPerBlockM[ver] * BlocksM[ver];

    private static byte[] Bits(int ver, byte[] data)
    {
        var bits = new List<bool>();
        void Add(int value, int n)
        {
            for (int i = n - 1; i >= 0; i--) bits.Add(((value >> i) & 1) != 0);
        }
        Add(0b0100, 4);
        Add(data.Length, ver <= 9 ? 8 : 16);
        foreach (var b in data) Add(b, 8);
        var cap = DataCodewords(ver) * 8;
        Add(0, Math.Min(4, cap - bits.Count));
        Add(0, (8 - bits.Count % 8) % 8);
        for (int pad = 0xEC; bits.Count < cap; pad ^= 0xEC ^ 0x11) Add(pad, 8);
        var bytes = new byte[bits.Count / 8];
        for (int i = 0; i < bits.Count; i++) if (bits[i]) bytes[i >> 3] |= (byte)(1 << (7 - (i & 7)));
        return bytes;
    }

    private static byte[] AddEcc(int ver, byte[] data)
    {
        int numBlocks = BlocksM[ver], eccLen = EccPerBlockM[ver];
        int raw = RawModules(ver) / 8;
        int numShort = numBlocks - raw % numBlocks;
        int shortLen = raw / numBlocks;
        var divisor = RsDivisor(eccLen);
        var blocks = new List<byte[]>();
        for (int i = 0, k = 0; i < numBlocks; i++)
        {
            var len = shortLen - eccLen + (i < numShort ? 0 : 1);
            var dat = data[k..(k + len)];
            k += len;
            var ecc = RsRemainder(dat, divisor);
            var block = new byte[shortLen + 1];
            Array.Copy(dat, block, dat.Length);
            // Short blocks get a placeholder before their ECC, skipped when interleaving.
            Array.Copy(ecc, 0, block, block.Length - eccLen, eccLen);
            blocks.Add(block);
        }
        var result = new List<byte>(raw);
        for (int i = 0; i < blocks[0].Length; i++)
            for (int j = 0; j < blocks.Count; j++)
                if (i != shortLen - eccLen || j >= numShort) result.Add(blocks[j][i]);
        return result.ToArray();
    }

    private static byte Mul(int x, int y)
    {
        int z = 0;
        for (int i = 7; i >= 0; i--)
        {
            z = (z << 1) ^ ((z >> 7) * 0x11D);
            z ^= ((y >> i) & 1) * x;
        }
        return (byte)z;
    }

    private static byte[] RsDivisor(int degree)
    {
        var r = new byte[degree];
        r[degree - 1] = 1;
        int root = 1;
        for (int i = 0; i < degree; i++)
        {
            for (int j = 0; j < r.Length; j++)
            {
                r[j] = Mul(r[j], root);
                if (j + 1 < r.Length) r[j] ^= r[j + 1];
            }
            root = Mul(root, 0x02);
        }
        return r;
    }

    private static byte[] RsRemainder(byte[] data, byte[] divisor)
    {
        var r = new byte[divisor.Length];
        foreach (var b in data)
        {
            var factor = b ^ r[0];
            Array.Copy(r, 1, r, 0, r.Length - 1);
            r[^1] = 0;
            for (int i = 0; i < r.Length; i++) r[i] ^= Mul(divisor[i], factor);
        }
        return r;
    }

    // ---- drawing ----

    private void Set(int x, int y, bool dark)
    {
        _modules[y, x] = dark;
        _function[y, x] = true;
    }

    private void DrawFunctionPatterns(int ver)
    {
        for (int i = 0; i < Size; i++)
        {
            Set(6, i, i % 2 == 0);
            Set(i, 6, i % 2 == 0);
        }
        Finder(3, 3);
        Finder(Size - 4, 3);
        Finder(3, Size - 4);
        var align = AlignmentPositions(ver);
        for (int i = 0; i < align.Length; i++)
            for (int j = 0; j < align.Length; j++)
                if (!((i == 0 && j == 0) || (i == 0 && j == align.Length - 1) || (i == align.Length - 1 && j == 0)))
                    for (int dy = -2; dy <= 2; dy++)
                        for (int dx = -2; dx <= 2; dx++)
                            Set(align[i] + dx, align[j] + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
        DrawFormat(0);
        if (ver >= 7)
        {
            int rem = ver;
            for (int i = 0; i < 12; i++) rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
            var bits = (ver << 12) | rem;
            for (int i = 0; i < 18; i++)
            {
                var bit = ((bits >> i) & 1) != 0;
                int a = Size - 11 + i % 3, b = i / 3;
                Set(a, b, bit);
                Set(b, a, bit);
            }
        }
    }

    private void Finder(int x, int y)
    {
        for (int dy = -4; dy <= 4; dy++)
            for (int dx = -4; dx <= 4; dx++)
            {
                int xx = x + dx, yy = y + dy;
                if (xx < 0 || xx >= Size || yy < 0 || yy >= Size) continue;
                var d = Math.Max(Math.Abs(dx), Math.Abs(dy));
                Set(xx, yy, d != 2 && d != 4);
            }
    }

    private static int[] AlignmentPositions(int ver)
    {
        if (ver == 1) return [];
        int n = ver / 7 + 2;
        int step = (ver * 8 + n * 3 + 5) / (n * 4 - 4) * 2;
        var r = new int[n];
        r[0] = 6;
        for (int i = n - 1, pos = ver * 4 + 10; i >= 1; i--, pos -= step) r[i] = pos;
        return r;
    }

    private void DrawFormat(int mask)
    {
        // Level M is 0b00.
        int data = (0 << 3) | mask;
        int rem = data;
        for (int i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
        int bits = ((data << 10) | rem) ^ 0x5412;
        bool B(int i) => ((bits >> i) & 1) != 0;
        for (int i = 0; i <= 5; i++) Set(8, i, B(i));
        Set(8, 7, B(6));
        Set(8, 8, B(7));
        Set(7, 8, B(8));
        for (int i = 9; i < 15; i++) Set(14 - i, 8, B(i));
        for (int i = 0; i < 8; i++) Set(Size - 1 - i, 8, B(i));
        for (int i = 8; i < 15; i++) Set(8, Size - 15 + i, B(i));
        Set(8, Size - 8, true);
    }

    private void DrawCodewords(byte[] data)
    {
        int i = 0;
        for (int right = Size - 1; right >= 1; right -= 2)
        {
            if (right == 6) right = 5;
            for (int vert = 0; vert < Size; vert++)
                for (int j = 0; j < 2; j++)
                {
                    int x = right - j;
                    bool upward = ((right + 1) & 2) == 0;
                    int y = upward ? Size - 1 - vert : vert;
                    if (!_function[y, x] && i < data.Length * 8)
                    {
                        _modules[y, x] = ((data[i >> 3] >> (7 - (i & 7))) & 1) != 0;
                        i++;
                    }
                }
        }
    }

    private void ApplyMask(int mask)
    {
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                if (_function[y, x]) continue;
                bool flip = mask switch
                {
                    0 => (x + y) % 2 == 0,
                    1 => y % 2 == 0,
                    2 => x % 3 == 0,
                    3 => (x + y) % 3 == 0,
                    4 => (x / 3 + y / 2) % 2 == 0,
                    5 => x * y % 2 + x * y % 3 == 0,
                    6 => (x * y % 2 + x * y % 3) % 2 == 0,
                    _ => ((x + y) % 2 + x * y % 3) % 2 == 0,
                };
                if (flip) _modules[y, x] = !_modules[y, x];
            }
    }

    /// <summary>A simplified penalty: runs, 2 × 2 blocks and dark balance.</summary>
    private long Penalty()
    {
        long p = 0;
        for (int pass = 0; pass < 2; pass++)
            for (int a = 0; a < Size; a++)
            {
                int run = 1;
                for (int b = 1; b < Size; b++)
                {
                    bool cur = pass == 0 ? _modules[a, b] : _modules[b, a];
                    bool prev = pass == 0 ? _modules[a, b - 1] : _modules[b - 1, a];
                    if (cur == prev) run++;
                    else { if (run >= 5) p += run - 2; run = 1; }
                }
                if (run >= 5) p += run - 2;
            }
        int dark = 0;
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                if (_modules[y, x]) dark++;
                if (x + 1 < Size && y + 1 < Size)
                {
                    var c = _modules[y, x];
                    if (c == _modules[y, x + 1] && c == _modules[y + 1, x] && c == _modules[y + 1, x + 1]) p += 3;
                }
            }
        var total = Size * Size;
        p += (Math.Abs(dark * 20 - total * 10) + total - 1) / total * 10;
        return p;
    }

    /// <summary>The code as one path, with a quiet zone, on white.</summary>
    public static FrameworkElement View(string text, double size, Color dark)
    {
        var qr = Encode(text);
        var quiet = 2;
        var n = qr.Size + quiet * 2;
        var cell = size / n;
        var group = new GeometryGroup { FillRule = FillRule.Nonzero };
        for (int y = 0; y < qr.Size; y++)
            for (int x = 0; x < qr.Size; x++)
                if (qr[x, y])
                    group.Children.Add(new RectangleGeometry { Rect = new((x + quiet) * cell, (y + quiet) * cell, cell + 0.02, cell + 0.02) });
        var path = new XPath { Data = group, Fill = new SolidColorBrush(dark) };
        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(6),
            Background = new SolidColorBrush(Microsoft.UI.Colors.White),
            Child = new Canvas { Children = { path } },
        };
    }
}

using System;
using System.Collections.Generic;
using System.Text;

namespace SentriPet
{
    /// <summary>
    /// A QR code (ISO/IEC 18004) for the phone pairing link (3.0, #48): byte mode, versions 1–40, error correction
    /// L/M/Q/H, the mask with the lowest penalty. Built in so the app needs no extra package; the core tests check it
    /// against an independent decoder. Modules[y, x] is true for a dark module; the quiet zone is not included.
    /// </summary>
    sealed class QrCode
    {
        public enum Ecc { Low = 0, Medium = 1, Quartile = 2, High = 3 }

        public readonly int Version, Size, Mask;
        public readonly Ecc Level;
        readonly bool[,] modules;
        readonly bool[,] function;

        public bool this[int x, int y] { get { return modules[y, x]; } }

        /// <summary>The smallest code that holds the text (UTF-8), or an exception when even version 40 is too small.</summary>
        public static QrCode Encode(string text, Ecc level = Ecc.Medium)
        {
            return Encode(Encoding.UTF8.GetBytes(text ?? ""), level);
        }

        public static QrCode Encode(byte[] data, Ecc level = Ecc.Medium, int forceMask = -1)
        {
            int version = 1, capacityBits = 0;
            for (; version <= 40; version++)
            {
                capacityBits = DataCodewords(version, level) * 8;
                if (4 + CountBits(version) + data.Length * 8 <= capacityBits) break;
            }
            if (version > 40) throw new ArgumentException("too much data for a QR code: " + data.Length + " bytes");

            var bits = new List<bool>(capacityBits);
            Append(bits, 0x4, 4);                                  // byte mode
            Append(bits, data.Length, CountBits(version));
            foreach (byte b in data) Append(bits, b, 8);
            Append(bits, 0, Math.Min(4, capacityBits - bits.Count));   // terminator
            Append(bits, 0, (8 - bits.Count % 8) % 8);
            for (int pad = 0xEC; bits.Count < capacityBits; pad ^= 0xEC ^ 0x11) Append(bits, pad, 8);

            var codewords = new byte[bits.Count / 8];
            for (int i = 0; i < bits.Count; i++) if (bits[i]) codewords[i >> 3] |= (byte)(0x80 >> (i & 7));
            return new QrCode(version, level, codewords, forceMask);
        }

        QrCode(int version, Ecc level, byte[] dataCodewords, int forceMask)
        {
            Version = version;
            Level = level;
            Size = version * 4 + 17;
            modules = new bool[Size, Size];
            function = new bool[Size, Size];
            DrawFunctionPatterns();
            DrawCodewords(AddEccAndInterleave(dataCodewords));

            int best = forceMask;
            if (best < 0)
            {
                int lowest = int.MaxValue;
                for (int m = 0; m < 8; m++)
                {
                    ApplyMask(m);
                    DrawFormatBits(m);
                    int p = Penalty();
                    if (p < lowest) { lowest = p; best = m; }
                    ApplyMask(m);   // undo (XOR)
                }
            }
            Mask = best;
            ApplyMask(best);
            DrawFormatBits(best);
        }

        // ------------------------------------------------------------------ tables (index 0 unused)

        static readonly int[,] EccPerBlock =
        {
            { -1,  7, 10, 15, 20, 26, 18, 20, 24, 30, 18, 20, 24, 26, 30, 22, 24, 28, 30, 28, 28, 28, 28, 30, 30, 26, 28, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30 },
            { -1, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24, 28, 28, 26, 26, 26, 26, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28 },
            { -1, 13, 22, 18, 26, 18, 24, 18, 22, 20, 24, 28, 26, 24, 20, 30, 24, 28, 28, 26, 30, 28, 30, 30, 30, 30, 28, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30 },
            { -1, 17, 28, 22, 16, 22, 28, 26, 26, 24, 28, 24, 28, 22, 24, 24, 30, 28, 28, 26, 28, 30, 24, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30 },
        };

        static readonly int[,] Blocks =
        {
            { -1, 1, 1, 1, 1, 1, 2, 2, 2, 2,  4,  4,  4,  4,  4,  6,  6,  6,  6,  7,  8,  8,  9,  9, 10, 12, 12, 12, 13, 14, 15, 16, 17, 18, 19, 19, 20, 21, 22, 24, 25 },
            { -1, 1, 1, 1, 2, 2, 4, 4, 4, 5,  5,  5,  8,  9,  9, 10, 10, 11, 13, 14, 16, 17, 17, 18, 20, 21, 23, 25, 26, 28, 29, 31, 33, 35, 37, 38, 40, 43, 45, 47, 49 },
            { -1, 1, 1, 2, 2, 4, 4, 6, 6, 8,  8,  8, 10, 12, 16, 12, 17, 16, 18, 21, 20, 23, 23, 25, 27, 29, 34, 34, 35, 38, 40, 43, 45, 48, 51, 53, 56, 59, 62, 65, 68 },
            { -1, 1, 1, 2, 4, 4, 4, 5, 6, 8,  8, 11, 11, 16, 16, 18, 16, 19, 21, 25, 25, 25, 34, 30, 32, 35, 37, 40, 42, 45, 48, 51, 54, 57, 60, 63, 66, 70, 74, 77, 81 },
        };

        static int CountBits(int version) { return version <= 9 ? 8 : 16; }

        /// <summary>Modules left for data and error correction after the function patterns.</summary>
        static int RawDataModules(int version)
        {
            int result = (16 * version + 128) * version + 64;
            if (version >= 2)
            {
                int align = version / 7 + 2;
                result -= (25 * align - 10) * align - 55;
                if (version >= 7) result -= 36;
            }
            return result;
        }

        internal static int DataCodewords(int version, Ecc level)
        {
            return RawDataModules(version) / 8 - EccPerBlock[(int)level, version] * Blocks[(int)level, version];
        }

        static void Append(List<bool> bits, int value, int count)
        {
            for (int i = count - 1; i >= 0; i--) bits.Add(((value >> i) & 1) != 0);
        }

        // ------------------------------------------------------------------ function patterns

        void Set(int x, int y, bool dark)
        {
            modules[y, x] = dark;
            function[y, x] = true;
        }

        void DrawFunctionPatterns()
        {
            for (int i = 0; i < Size; i++)
            {
                Set(6, i, i % 2 == 0);
                Set(i, 6, i % 2 == 0);
            }
            DrawFinder(3, 3);
            DrawFinder(Size - 4, 3);
            DrawFinder(3, Size - 4);
            var align = AlignmentPositions();
            int n = align.Length;
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                {
                    if ((i == 0 && j == 0) || (i == 0 && j == n - 1) || (i == n - 1 && j == 0)) continue;
                    for (int dy = -2; dy <= 2; dy++)
                        for (int dx = -2; dx <= 2; dx++)
                            Set(align[i] + dx, align[j] + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
                }
            DrawFormatBits(0);   // reserve the area; drawn for real after the mask is chosen
            DrawVersion();
        }

        void DrawFinder(int cx, int cy)
        {
            for (int dy = -4; dy <= 4; dy++)
                for (int dx = -4; dx <= 4; dx++)
                {
                    int x = cx + dx, y = cy + dy;
                    if (x < 0 || x >= Size || y < 0 || y >= Size) continue;
                    int d = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    Set(x, y, d != 2 && d != 4);
                }
        }

        int[] AlignmentPositions()
        {
            if (Version == 1) return new int[0];
            int n = Version / 7 + 2;
            int step = (Version * 8 + n * 3 + 5) / (n * 4 - 4) * 2;
            var result = new int[n];
            result[0] = 6;
            for (int i = n - 1, pos = Size - 7; i >= 1; i--, pos -= step) result[i] = pos;
            return result;
        }

        void DrawFormatBits(int mask)
        {
            int level = Level == Ecc.Low ? 1 : Level == Ecc.Medium ? 0 : Level == Ecc.Quartile ? 3 : 2;
            int data = level << 3 | mask;
            int rem = data;
            for (int i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
            int bits = (data << 10 | rem) ^ 0x5412;
            for (int i = 0; i <= 5; i++) Set(8, i, Bit(bits, i));
            Set(8, 7, Bit(bits, 6));
            Set(8, 8, Bit(bits, 7));
            Set(7, 8, Bit(bits, 8));
            for (int i = 9; i < 15; i++) Set(14 - i, 8, Bit(bits, i));
            for (int i = 0; i < 8; i++) Set(Size - 1 - i, 8, Bit(bits, i));
            for (int i = 8; i < 15; i++) Set(8, Size - 15 + i, Bit(bits, i));
            Set(8, Size - 8, true);   // always dark
        }

        void DrawVersion()
        {
            if (Version < 7) return;
            int rem = Version;
            for (int i = 0; i < 12; i++) rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
            int bits = Version << 12 | rem;
            for (int i = 0; i < 18; i++)
            {
                bool bit = Bit(bits, i);
                int a = Size - 11 + i % 3, b = i / 3;
                Set(a, b, bit);
                Set(b, a, bit);
            }
        }

        static bool Bit(int x, int i) { return ((x >> i) & 1) != 0; }

        // ------------------------------------------------------------------ data

        byte[] AddEccAndInterleave(byte[] data)
        {
            int blocks = Blocks[(int)Level, Version], eccLen = EccPerBlock[(int)Level, Version];
            int raw = RawDataModules(Version) / 8;
            int shortBlocks = blocks - raw % blocks, shortLen = raw / blocks;
            var divisor = RsDivisor(eccLen);
            var all = new byte[blocks][];
            for (int i = 0, k = 0; i < blocks; i++)
            {
                int len = shortLen - eccLen + (i < shortBlocks ? 0 : 1);
                var dat = new byte[len];
                Array.Copy(data, k, dat, 0, len);
                k += len;
                var block = new byte[shortLen + 1];
                Array.Copy(dat, block, len);
                var ecc = RsRemainder(dat, divisor);
                Array.Copy(ecc, 0, block, block.Length - eccLen, eccLen);
                all[i] = block;
            }
            var result = new byte[raw];
            for (int i = 0, k = 0; i < all[0].Length; i++)
                for (int j = 0; j < all.Length; j++)
                    if (i != shortLen - eccLen || j >= shortBlocks) result[k++] = all[j][i];
            return result;
        }

        static byte[] RsDivisor(int degree)
        {
            var result = new byte[degree];
            result[degree - 1] = 1;
            int root = 1;
            for (int i = 0; i < degree; i++)
            {
                for (int j = 0; j < degree; j++)
                {
                    result[j] = (byte)RsMultiply(result[j], root);
                    if (j + 1 < degree) result[j] ^= result[j + 1];
                }
                root = RsMultiply(root, 2);
            }
            return result;
        }

        static byte[] RsRemainder(byte[] data, byte[] divisor)
        {
            var result = new byte[divisor.Length];
            foreach (byte b in data)
            {
                int factor = b ^ result[0];
                Array.Copy(result, 1, result, 0, result.Length - 1);
                result[result.Length - 1] = 0;
                for (int i = 0; i < result.Length; i++) result[i] ^= (byte)RsMultiply(divisor[i], factor);
            }
            return result;
        }

        static int RsMultiply(int x, int y)
        {
            int z = 0;
            for (int i = 7; i >= 0; i--)
            {
                z = (z << 1) ^ ((z >> 7) * 0x11D);
                z ^= ((y >> i) & 1) * x;
            }
            return z & 0xFF;
        }

        void DrawCodewords(byte[] data)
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
                        if (!function[y, x] && i < data.Length * 8)
                        {
                            modules[y, x] = ((data[i >> 3] >> (7 - (i & 7))) & 1) != 0;
                            i++;
                        }
                    }
            }
        }

        void ApplyMask(int mask)
        {
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    if (function[y, x]) continue;
                    bool invert;
                    switch (mask)
                    {
                        case 0: invert = (x + y) % 2 == 0; break;
                        case 1: invert = y % 2 == 0; break;
                        case 2: invert = x % 3 == 0; break;
                        case 3: invert = (x + y) % 3 == 0; break;
                        case 4: invert = (x / 3 + y / 2) % 2 == 0; break;
                        case 5: invert = x * y % 2 + x * y % 3 == 0; break;
                        case 6: invert = (x * y % 2 + x * y % 3) % 2 == 0; break;
                        default: invert = ((x + y) % 2 + x * y % 3) % 2 == 0; break;
                    }
                    if (invert) modules[y, x] = !modules[y, x];
                }
        }

        /// <summary>The standard penalty (runs, 2×2 blocks, finder look-alikes, dark balance): lower scans better.</summary>
        int Penalty()
        {
            int score = 0, dark = 0;
            for (int pass = 0; pass < 2; pass++)
                for (int a = 0; a < Size; a++)
                {
                    int run = 0;
                    bool last = false;
                    var line = new bool[Size];
                    for (int b = 0; b < Size; b++)
                    {
                        bool m = pass == 0 ? modules[a, b] : modules[b, a];
                        line[b] = m;
                        if (b > 0 && m == last) run++;
                        else
                        {
                            if (run >= 5) score += run - 2;
                            run = 1;
                        }
                        last = m;
                    }
                    if (run >= 5) score += run - 2;
                    for (int b = 0; b + 11 <= Size; b++)
                        if (Matches(line, b, true) || Matches(line, b, false)) score += 40;
                }
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    if (modules[y, x]) dark++;
                    if (x + 1 < Size && y + 1 < Size)
                    {
                        bool c = modules[y, x];
                        if (c == modules[y, x + 1] && c == modules[y + 1, x] && c == modules[y + 1, x + 1]) score += 3;
                    }
                }
            int total = Size * Size;
            int k = (Math.Abs(dark * 20 - total * 10) + total - 1) / total - 1;
            return score + Math.Max(0, k) * 10;
        }

        static readonly bool[] Finder = { true, false, true, true, true, false, true, false, false, false, false };

        static bool Matches(bool[] line, int at, bool forward)
        {
            for (int i = 0; i < 11; i++)
                if (line[at + i] != Finder[forward ? i : 10 - i]) return false;
            return true;
        }

        /// <summary>The code as a PBM picture (a P1 text file, each module <paramref name="scale"/> pixels, 4 modules of quiet zone).</summary>
        public string ToPbm(int scale)
        {
            int n = (Size + 8) * scale;
            var sb = new StringBuilder();
            sb.Append("P1\n").Append(n).Append(' ').Append(n).Append('\n');
            for (int py = 0; py < n; py++)
            {
                int y = py / scale - 4;
                for (int px = 0; px < n; px++)
                {
                    int x = px / scale - 4;
                    bool d = x >= 0 && y >= 0 && x < Size && y < Size && modules[y, x];
                    sb.Append(d ? '1' : '0');
                }
                sb.Append('\n');
            }
            return sb.ToString();
        }
    }
}

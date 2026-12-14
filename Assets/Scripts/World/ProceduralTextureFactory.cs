using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ben10.PhaseZero
{
    public static class ProceduralTextureFactory
    {
        private static readonly Color[] WallPalette =
        {
            new Color(0.34f, 0.15f, 0.11f),
            new Color(0.43f, 0.45f, 0.48f),
            new Color(0.08f, 0.17f, 0.25f),
            new Color(0.12f, 0.13f, 0.18f),
        };

        private static readonly Color[][] SignPalettes =
        {
            new[] { new Color(0.03f, 0.08f, 0.12f), new Color(0.15f, 1f, 0.55f) },
            new[] { new Color(0.12f, 0.02f, 0.18f), new Color(1f, 0.22f, 0.72f) },
            new[] { new Color(0.16f, 0.06f, 0.01f), new Color(1f, 0.72f, 0.16f) },
            new[] { new Color(0.02f, 0.09f, 0.2f), new Color(0.2f, 0.72f, 1f) },
            new[] { new Color(0.14f, 0.02f, 0.03f), new Color(1f, 0.36f, 0.24f) },
        };

        public static void CreateFacade(int style, int seed, out Texture2D albedo, out Texture2D emission)
        {
            const int width = 256;
            const int height = 512;
            Color[] pixels = new Color[width * height];
            Color[] glow = new Color[width * height];
            System.Random random = new System.Random(seed + style * 991);
            Color wall = WallPalette[Mathf.Clamp(style, 0, WallPalette.Length - 1)];
            bool glass = style >= 2;

            for (int y = 0; y < height; y++)
            {
                float floorShade = 0.94f + 0.06f * Mathf.Sin(y * 0.11f);
                for (int x = 0; x < width; x++)
                {
                    int index = y * width + x;
                    float grain = (float)(random.NextDouble() - 0.5) * 0.025f;
                    pixels[index] = wall * (floorShade + grain);
                    pixels[index].a = 1f;
                    glow[index] = Color.black;
                }
            }

            const int columns = 4;
            const int rows = 8;
            int cellW = width / columns;
            int cellH = height / rows;
            for (int row = 0; row < rows; row++)
            {
                for (int column = 0; column < columns; column++)
                {
                    int marginX = glass ? 5 : 14;
                    int marginY = glass ? 6 : 15;
                    int x0 = column * cellW + marginX;
                    int y0 = row * cellH + marginY;
                    int windowW = cellW - marginX * 2;
                    int windowH = cellH - marginY * 2;
                    bool lit = random.NextDouble() < (glass ? 0.52 : 0.38);
                    Color glassColor = lit
                        ? Color.Lerp(new Color(1f, 0.69f, 0.32f), new Color(0.36f, 0.78f, 1f), (float)random.NextDouble() * 0.35f)
                        : new Color(0.035f, 0.065f, 0.09f);
                    Color emissionColor = lit ? glassColor * (0.65f + (float)random.NextDouble() * 0.35f) : Color.black;

                    Fill(pixels, width, height, x0, y0, windowW, windowH, glassColor);
                    Fill(glow, width, height, x0, y0, windowW, windowH, emissionColor);
                    if (!glass)
                    {
                        Fill(pixels, width, height, x0 + windowW / 2 - 1, y0, 2, windowH, wall * 0.7f);
                        Fill(glow, width, height, x0 + windowW / 2 - 1, y0, 2, windowH, Color.black);
                    }
                }
            }

            albedo = MakeTexture("FacadeAlbedo_" + style, width, height, pixels, TextureWrapMode.Repeat);
            emission = MakeTexture("FacadeEmission_" + style, width, height, glow, TextureWrapMode.Repeat);
        }

        public static Texture2D CreateStorefront()
        {
            const int width = 256;
            const int height = 64;
            Color[] pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    bool mullion = x % 42 < 4 || y < 5 || y > height - 5;
                    bool glowBand = y > 43 && y < 49 && x % 42 >= 4;
                    pixels[y * width + x] = mullion
                        ? new Color(0.04f, 0.05f, 0.065f)
                        : glowBand ? new Color(0.15f, 0.85f, 0.62f) : new Color(0.055f, 0.12f, 0.16f);
                }
            }
            return MakeTexture("StorefrontAtlas", width, height, pixels, TextureWrapMode.Repeat);
        }

        public static Texture2D CreateSign(string text, int palette)
        {
            const int width = 512;
            const int height = 256;
            Color[] colors = SignPalettes[((palette % SignPalettes.Length) + SignPalettes.Length) % SignPalettes.Length];
            Color[] pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
            {
                float t = (float)y / height;
                for (int x = 0; x < width; x++)
                {
                    bool border = x < 8 || x >= width - 8 || y < 8 || y >= height - 8;
                    bool scanline = y % 8 == 0;
                    Color background = colors[0] * (0.75f + 0.35f * t);
                    if (scanline) background *= 0.72f;
                    pixels[y * width + x] = border ? colors[1] * 0.8f : background;
                }
            }

            string upper = (text ?? "OMNI 10").ToUpperInvariant();
            int scale = Mathf.Clamp(width / Mathf.Max(1, upper.Length * 6 + 4), 3, 11);
            int textWidth = upper.Length * 6 * scale - scale;
            int xStart = (width - textWidth) / 2;
            int yStart = (height - 7 * scale) / 2;
            for (int i = 0; i < upper.Length; i++)
                DrawGlyph(pixels, width, height, upper[i], xStart + i * 6 * scale, yStart, scale, colors[1]);

            Texture2D texture = MakeTexture("Neon_" + upper, width, height, pixels, TextureWrapMode.Clamp);
            texture.filterMode = FilterMode.Bilinear;
            return texture;
        }

        public static Texture2D CreateRadialParticle()
        {
            const int size = 64;
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float distance = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), Vector2.one * (size * 0.5f)) / (size * 0.5f);
                    float alpha = Mathf.Pow(Mathf.Clamp01(1f - distance), 2.2f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            return MakeTexture("EnergyParticle", size, size, pixels, TextureWrapMode.Clamp);
        }

        public static Texture2D CreateRing()
        {
            const int size = 128;
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float distance = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), Vector2.one * (size * 0.5f)) / (size * 0.5f);
                    float ring = Mathf.Clamp01(1f - Mathf.Abs(distance - 0.82f) / 0.14f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, ring * ring);
                }
            }
            return MakeTexture("EnergyRing", size, size, pixels, TextureWrapMode.Clamp);
        }

        private static Texture2D MakeTexture(string name, int width, int height, Color[] pixels, TextureWrapMode wrap)
        {
            Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, true, false)
            {
                name = name,
                wrapMode = wrap,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 4,
            };
            texture.SetPixels(pixels);
            texture.Apply(true, false);
            return texture;
        }

        private static void Fill(Color[] pixels, int width, int height, int x0, int y0, int w, int h, Color color)
        {
            for (int y = Math.Max(0, y0); y < Math.Min(height, y0 + h); y++)
                for (int x = Math.Max(0, x0); x < Math.Min(width, x0 + w); x++)
                    pixels[y * width + x] = color;
        }

        private static void DrawGlyph(Color[] pixels, int width, int height, char glyph, int x0, int y0, int scale, Color color)
        {
            string[] rows = Glyphs.TryGetValue(glyph, out string[] value) ? value : Glyphs['?'];
            for (int row = 0; row < 7; row++)
                for (int column = 0; column < 5; column++)
                    if (rows[row][column] == '1')
                        Fill(pixels, width, height, x0 + column * scale, height - (y0 + (row + 1) * scale), scale, scale, color);
        }

        private static readonly Dictionary<char, string[]> Glyphs = new Dictionary<char, string[]>
        {
            ['A'] = new[]{"01110","10001","10001","11111","10001","10001","10001"},
            ['B'] = new[]{"11110","10001","10001","11110","10001","10001","11110"},
            ['C'] = new[]{"01111","10000","10000","10000","10000","10000","01111"},
            ['D'] = new[]{"11110","10001","10001","10001","10001","10001","11110"},
            ['E'] = new[]{"11111","10000","10000","11110","10000","10000","11111"},
            ['F'] = new[]{"11111","10000","10000","11110","10000","10000","10000"},
            ['G'] = new[]{"01111","10000","10000","10111","10001","10001","01111"},
            ['H'] = new[]{"10001","10001","10001","11111","10001","10001","10001"},
            ['I'] = new[]{"11111","00100","00100","00100","00100","00100","11111"},
            ['J'] = new[]{"00111","00010","00010","00010","10010","10010","01100"},
            ['K'] = new[]{"10001","10010","10100","11000","10100","10010","10001"},
            ['L'] = new[]{"10000","10000","10000","10000","10000","10000","11111"},
            ['M'] = new[]{"10001","11011","10101","10101","10001","10001","10001"},
            ['N'] = new[]{"10001","11001","10101","10011","10001","10001","10001"},
            ['O'] = new[]{"01110","10001","10001","10001","10001","10001","01110"},
            ['P'] = new[]{"11110","10001","10001","11110","10000","10000","10000"},
            ['Q'] = new[]{"01110","10001","10001","10001","10101","10010","01101"},
            ['R'] = new[]{"11110","10001","10001","11110","10100","10010","10001"},
            ['S'] = new[]{"01111","10000","10000","01110","00001","00001","11110"},
            ['T'] = new[]{"11111","00100","00100","00100","00100","00100","00100"},
            ['U'] = new[]{"10001","10001","10001","10001","10001","10001","01110"},
            ['V'] = new[]{"10001","10001","10001","10001","10001","01010","00100"},
            ['W'] = new[]{"10001","10001","10001","10101","10101","11011","10001"},
            ['X'] = new[]{"10001","10001","01010","00100","01010","10001","10001"},
            ['Y'] = new[]{"10001","10001","01010","00100","00100","00100","00100"},
            ['Z'] = new[]{"11111","00001","00010","00100","01000","10000","11111"},
            ['0'] = new[]{"01110","10011","10101","10101","11001","10001","01110"},
            ['1'] = new[]{"00100","01100","00100","00100","00100","00100","01110"},
            ['2'] = new[]{"01110","10001","00001","00010","00100","01000","11111"},
            ['3'] = new[]{"11110","00001","00001","01110","00001","00001","11110"},
            ['4'] = new[]{"00010","00110","01010","10010","11111","00010","00010"},
            ['5'] = new[]{"11111","10000","10000","11110","00001","00001","11110"},
            ['6'] = new[]{"01110","10000","10000","11110","10001","10001","01110"},
            ['7'] = new[]{"11111","00001","00010","00100","01000","01000","01000"},
            ['8'] = new[]{"01110","10001","10001","01110","10001","10001","01110"},
            ['9'] = new[]{"01110","10001","10001","01111","00001","00001","01110"},
            [' '] = new[]{"00000","00000","00000","00000","00000","00000","00000"},
            ['-'] = new[]{"00000","00000","00000","11111","00000","00000","00000"},
            ['?'] = new[]{"01110","10001","00001","00010","00100","00000","00100"},
        };
    }
}

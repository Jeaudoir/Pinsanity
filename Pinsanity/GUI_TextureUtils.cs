// ============================================================================
// GUI_TextureUtils.cs
// Pinsanity
// ============================================================================
//
// PURPOSE:
//   Generates antialiased textures for use as UI graphics.
//   Called once at initialization: textures are reused every frame.
//
//   MakeCircleTexture visits every pixel in a square texture, computes its
//   distance from the center using the Pythagorean theorem, calculates
//   subpixel alpha values for the outer edge and border ring separately,
//   and composites them together using Porter-Duff alpha blending. It does
//   this for every single pixel. To make a toggle button. The toggle button
//   is 20 pixels wide. The player clicks it without looking.
//
//   MakeResizeGripTexture draws six antialiased dots in a staircase pattern
//   inside a 24x24 texture, using nested loops, origin offset calculations,
//   a configurable margin, and per-pixel Porter-Duff compositing for each dot.
//   The result looks exactly like a resize corner from 1999.
//
//   AlphaBlend implements the Porter-Duff "over" operation from scratch.
//   Porter and Duff published the paper in 1984. Forty years of computer
//   graphics research live in this twelve-line private method, compositing
//   colors for a mod about putting dots on a Viking map.
//
// USAGE:
//   Texture2D tex = GUI_TextureUtils.MakeCircleTexture(size, fill, border, borderSize);
//
// ============================================================================

using UnityEngine;

namespace Pinsanity
{
    public static class GUI_TextureUtils
    {
        /// <summary>
        /// Creates a square Texture2D containing an antialiased filled circle.
        /// </summary>
        /// <param name="size">Width and height of the texture in pixels.</param>
        /// <param name="fillColor">Interior fill color.</param>
        /// <param name="borderColor">Border ring color.</param>
        /// <param name="borderSize">Border ring thickness in pixels.</param>
        public static Texture2D MakeCircleTexture(int size, Color fillColor, Color borderColor, float borderSize)
        {
            var tex    = new Texture2D(size, size, TextureFormat.ARGB32, false);
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode   = TextureWrapMode.Clamp;

            // Pixel centers run 0 to size-1, so the true center is (size-1)/2.
            float cx     = (size - 1) * 0.5f;
            float cy     = (size - 1) * 0.5f;
            float radius = (size - 1) * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx   = x - cx;
                    float dy   = y - cy;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);

                    // Distance from the outer edge of the circle (positive = inside)
                    float outerDist = radius - dist;

                    // Fully outside the circle
                    if (outerDist < -1f)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }

                    // Alpha for the outer edge antialiasing (0 at edge, 1 inside)
                    float outerAlpha = Mathf.Clamp01(outerDist + 0.5f);

                    // Distance from the inner edge of the border ring
                    float innerDist  = dist - (radius - borderSize);
                    float borderAlpha = Mathf.Clamp01(innerDist + 0.5f);

                    Color pixel;
                    if (borderAlpha > 0f)
                    {
                        // In the border ring (blend border color over fill)
                        Color fill   = new Color(fillColor.r,   fillColor.g,   fillColor.b,   outerAlpha);
                        Color border = new Color(borderColor.r, borderColor.g, borderColor.b, outerAlpha * borderAlpha);
                        pixel = AlphaBlend(fill, border);
                    }
                    else
                    {
                        // Interior fill only
                        pixel = new Color(fillColor.r, fillColor.g, fillColor.b, outerAlpha);
                    }

                    tex.SetPixel(x, y, pixel);
                }
            }

            tex.Apply();
            Object.DontDestroyOnLoad(tex);
            return tex;
        }
        

        /// <summary>
        /// Creates a resize grip texture: a staircase pattern of antialiased dots,
        /// bottom-right aligned, to mimic the classic OS window resize corner grip.
        /// </summary>
        /// <param name="texSize">Width and height of the texture in pixels.</param>
        /// <param name="dotSize">Diameter of each dot in pixels.</param>
        /// <param name="dotGap">Gap between dots in pixels.</param>
        /// <param name="dotColor">Color of the dots.</param>
        public static Texture2D MakeResizeGripTexture(int texSize, int dotSize, int dotGap, Color dotColor)
        {
            var tex = new Texture2D(texSize, texSize, TextureFormat.ARGB32, false);
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode   = TextureWrapMode.Clamp;

            // Clear all pixels first
            for (int y = 0; y < texSize; y++)
                for (int x = 0; x < texSize; x++)
                    tex.SetPixel(x, y, Color.clear);

            // Staircase pattern: draw dots at positions where col >= (gridSize - 1 - row)
            // This produces the bottom-right triangle of a 3x3 grid:
            //   . . X
            //   . X X
            //   X X X
            int gridSize  = Layout.ResizeGripGridSize;
            int step      = dotSize + dotGap;
            int margin    = Layout.ResizeGripMargin;
            int gridPixels = gridSize * step - dotGap;
            int originX   = texSize - gridPixels - margin;
            int originY   = texSize - gridPixels - margin;

            for (int row = 0; row < gridSize; row++)
            {
                for (int col = 0; col < gridSize; col++)
                {
                    // Skip upper-left positions to form staircase (row inverted for Unity's bottom-left origin)
                    if (col < row) continue;

                    int dotCx = originX + col * step + dotSize / 2;
                    int dotCy = originY + row * step + dotSize / 2;
                    float radius = dotSize * 0.5f;

                    for (int py = 0; py < texSize; py++)
                    {
                        for (int px = 0; px < texSize; px++)
                        {
                            float dist     = Mathf.Sqrt((px - dotCx) * (px - dotCx) + (py - dotCy) * (py - dotCy));
                            float alpha    = Mathf.Clamp01(radius - dist + 0.5f);
                            if (alpha <= 0f) continue;

                            // Blend this dot over whatever is already in the pixel
                            Color existing = tex.GetPixel(px, py);
                            Color dot      = new Color(dotColor.r, dotColor.g, dotColor.b, dotColor.a * alpha);
                            tex.SetPixel(px, py, AlphaBlend(existing, dot));
                        }
                    }
                }
            }

            tex.Apply();
            Object.DontDestroyOnLoad(tex);
            return tex;
        }

        /// <summary>
        /// Alpha-blends 'top' over 'bottom' (standard Porter-Duff "over").
        /// </summary>
        private static Color AlphaBlend(Color bottom, Color top)
        {
            float a = top.a + bottom.a * (1f - top.a);
            if (a < 0.0001f) return Color.clear;
            float r = (top.r * top.a + bottom.r * bottom.a * (1f - top.a)) / a;
            float g = (top.g * top.a + bottom.g * bottom.a * (1f - top.a)) / a;
            float b = (top.b * top.a + bottom.b * bottom.a * (1f - top.a)) / a;
            return new Color(r, g, b, a);
        }
    }
}

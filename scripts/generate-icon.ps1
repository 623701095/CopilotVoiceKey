[CmdletBinding()]
param(
    [string]$SourceImage = "",
    [string]$OutPath = "",
    [string]$LogoPngOut = ""
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($OutPath)) {
    $OutPath = Join-Path $repoRoot "assets\CopilotVoiceKey.ico"
}
if ([string]::IsNullOrWhiteSpace($LogoPngOut)) {
    $LogoPngOut = Join-Path $repoRoot "assets\CopilotVoiceKey.png"
}

$outDir = Split-Path -Parent $OutPath
if (-not [string]::IsNullOrWhiteSpace($outDir)) {
    New-Item -ItemType Directory -Path $outDir -Force | Out-Null
}

$csharp = @'
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

public static class CvkIconBuilder
{
    private static GraphicsPath CreateRoundedRect(float x, float y, float w, float h, float r)
    {
        GraphicsPath path = new GraphicsPath();
        float d = r * 2.0f;
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + w - d, y, d, d, 270, 90);
        path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        path.AddArc(x, y + h - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static byte[] RenderFromSource(Image src, int size)
    {
        using (Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb))
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.Clear(Color.Transparent);

            float s = (float)size;
            float pad = size <= 24 ? s * 0.03f : s * 0.045f;
            float box = s - pad * 2.0f;
            float radius = box * 0.24f;

            // Gentle tight crop around artwork (10% margin trim, optically centered)
            float cropW = src.Width * 0.80f;
            float cropH = src.Height * 0.80f;
            float cropX = (src.Width - cropW) * 0.50f;
            float cropY = (src.Height - cropH) * 0.56f;
            RectangleF srcRect = new RectangleF(cropX, cropY, cropW, cropH);
            RectangleF dstRect = new RectangleF(pad, pad, box, box);

            using (GraphicsPath clipPath = CreateRoundedRect(pad, pad, box, box, radius))
            {
                g.SetClip(clipPath);
                using (ImageAttributes ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    PointF[] destPts = new PointF[]
                    {
                        new PointF(dstRect.Left, dstRect.Top),
                        new PointF(dstRect.Right, dstRect.Top),
                        new PointF(dstRect.Left, dstRect.Bottom)
                    };
                    g.DrawImage(src, destPts, srcRect, GraphicsUnit.Pixel, ia);
                }
                g.ResetClip();

                // Clean hairline frame so pearl-white squircle stays crisp on both light and dark backgrounds
                if (size >= 24)
                {
                    using (Pen border = new Pen(Color.FromArgb(105, 148, 163, 184), Math.Max(1.0f, s * 0.015f)))
                    {
                        g.DrawPath(border, clipPath);
                    }
                }
            }

            using (MemoryStream ms = new MemoryStream())
            {
                bmp.Save(ms, ImageFormat.Png);
                return ms.ToArray();
            }
        }
    }

    public static void BuildFromImage(string sourcePath, string icoPath, string logoPngPath)
    {
        using (Image src = Image.FromFile(sourcePath))
        {
            int[] sizes = new int[] { 16, 24, 32, 48, 64, 256 };
            List<byte[]> frames = new List<byte[]>();
            for (int i = 0; i < sizes.Length; i++)
            {
                frames.Add(RenderFromSource(src, sizes[i]));
            }

            if (!string.IsNullOrEmpty(logoPngPath))
            {
                byte[] logoBytes = RenderFromSource(src, 128);
                File.WriteAllBytes(logoPngPath, logoBytes);
            }

            using (MemoryStream ms = new MemoryStream())
            using (BinaryWriter bw = new BinaryWriter(ms))
            {
                bw.Write((ushort)0);
                bw.Write((ushort)1);
                bw.Write((ushort)sizes.Length);

                int offset = 6 + (16 * sizes.Length);
                for (int i = 0; i < sizes.Length; i++)
                {
                    byte dim = sizes[i] >= 256 ? (byte)0 : (byte)sizes[i];
                    bw.Write(dim);
                    bw.Write(dim);
                    bw.Write((byte)0);
                    bw.Write((byte)0);
                    bw.Write((ushort)1);
                    bw.Write((ushort)32);
                    bw.Write((uint)frames[i].Length);
                    bw.Write((uint)offset);
                    offset += frames[i].Length;
                }

                for (int i = 0; i < frames.Count; i++)
                {
                    bw.Write(frames[i]);
                }

                bw.Flush();
                File.WriteAllBytes(icoPath, ms.ToArray());
            }
        }
    }
}
'@

if (-not ("CvkIconBuilder" -as [type])) {
    Add-Type -TypeDefinition $csharp -ReferencedAssemblies System.Drawing
}

if ([string]::IsNullOrWhiteSpace($SourceImage) -or -not (Test-Path $SourceImage)) {
    if (Test-Path $OutPath) {
        Write-Host "Using existing icon: $OutPath"
        return
    }
    throw "SourceImage is required to generate a new icon."
}

[CvkIconBuilder]::BuildFromImage($SourceImage, $OutPath, $LogoPngOut)
Write-Host "Generated multi-size ICO: $OutPath"
Write-Host "Generated sidebar PNG: $LogoPngOut"

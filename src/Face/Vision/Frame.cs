namespace Face.Vision;

/// <summary>One camera picture: 4 bytes per pixel, blue-green-red-unused.</summary>
sealed record Frame(byte[] Pixels, int Width, int Height)
{
    public int Stride => Width * 4;

    /// <summary>
    /// Fills a (3, height, width) tensor by looking up, for every output pixel, the source point
    /// (a·x + b·y + c, d·x + e·y + f). Points outside the picture are black.
    /// </summary>
    public float[] Sample(int width, int height, double a, double b, double c, double d, double e, double f, bool rgb)
    {
        var o = new float[3 * width * height];
        int plane = width * height, first = rgb ? 2 : 0;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                double sx = a * x + b * y + c, sy = d * x + e * y + f;
                int x0 = (int)Math.Floor(sx), y0 = (int)Math.Floor(sy);
                if (x0 < -1 || y0 < -1 || x0 >= Width || y0 >= Height) continue;
                float fx = (float)(sx - x0), fy = (float)(sy - y0);
                int i = y * width + x;
                for (int k = 0; k < 3; k++)
                {
                    float top = At(x0, y0, k) * (1 - fx) + At(x0 + 1, y0, k) * fx;
                    float bottom = At(x0, y0 + 1, k) * (1 - fx) + At(x0 + 1, y0 + 1, k) * fx;
                    o[(rgb ? first - k : k) * plane + i] = top * (1 - fy) + bottom * fy;
                }
            }
        return o;
    }

    float At(int x, int y, int k) => x < 0 || y < 0 || x >= Width || y >= Height ? 0 : Pixels[(y * Width + x) * 4 + k];

    /// <summary>Average brightness (0–255) inside a rectangle.</summary>
    public double Brightness(Box r)
    {
        int x0 = Math.Max(0, (int)r.X), y0 = Math.Max(0, (int)r.Y);
        int x1 = Math.Min(Width, (int)(r.X + r.W)), y1 = Math.Min(Height, (int)(r.Y + r.H));
        double sum = 0; long n = 0;
        for (int y = y0; y < y1; y += 2)
            for (int x = x0; x < x1; x += 2)
            {
                int i = (y * Width + x) * 4;
                sum += .114 * Pixels[i] + .587 * Pixels[i + 1] + .299 * Pixels[i + 2]; n++;
            }
        return n == 0 ? 0 : sum / n;
    }
}

readonly record struct Pt(double X, double Y);
readonly record struct Box(double X, double Y, double W, double H);

/// <summary>A face found in a frame. Points are: eye, eye, nose, mouth corner, mouth corner, left to right in the picture.</summary>
sealed record FoundFace(Box Box, Pt[] Points, float Score)
{
    /// <summary>
    /// How far the head is turned, roughly -1 to 1; 0 is straight ahead, positive is towards the right of the picture.
    /// The nose sticks out, so it shifts sideways between the eyes when a real head turns. On a flat photo it hardly moves.
    /// </summary>
    public double Turn
    {
        get
        {
            var (l, r, n) = (Points[0], Points[1], Points[2]);
            double ex = r.X - l.X, ey = r.Y - l.Y, len2 = ex * ex + ey * ey;
            if (len2 < 1) return 0;
            double along = ((n.X - l.X) * ex + (n.Y - l.Y) * ey) / len2;   // 0 at the left eye, 1 at the right eye
            return Math.Clamp((along - .5) * 2, -2, 2);
        }
    }

    /// <summary>Vertical place of the nose between the eyes (0) and the mouth (1).</summary>
    public double Tilt
    {
        get
        {
            double eyes = (Points[0].Y + Points[1].Y) / 2, mouth = (Points[3].Y + Points[4].Y) / 2;
            return mouth - eyes < 1 ? .5 : (Points[2].Y - eyes) / (mouth - eyes);
        }
    }
}

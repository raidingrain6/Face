using System.Windows.Media;
using System.Windows.Media.Imaging;
using Face.Vision;

namespace FaceTests;

public sealed class Networks : IDisposable { internal FaceReader Reader { get; } = new(); public void Dispose() => Reader.Dispose(); }

public class PhotoTests(Networks n) : IClassFixture<Networks>
{
    static Frame Load(string name)
    {
        var b = new FormatConvertedBitmap(BitmapFrame.Create(new Uri(Path.Combine(AppContext.BaseDirectory, "Photos", name + ".jpg"))), PixelFormats.Bgr32, null, 0);
        var px = new byte[b.PixelWidth * b.PixelHeight * 4]; b.CopyPixels(px, b.PixelWidth * 4, 0); return new Frame(px, b.PixelWidth, b.PixelHeight);
    }
    float[] Code(string name) { var f = Load(name); return n.Reader.Encode(f, Assert.Single(n.Reader.All(f))); }

    [Theory, InlineData("jemison-1987", "jemison-1992"), InlineData("bluford-1978", "bluford-1992")]
    public void Knows_the_same_person_years_later(string a, string b) => Assert.True(FaceEncoder.Similarity(Code(a), Code(b)) >= FaceJudge.SamePerson);

    [Theory, InlineData("jemison-1992", "collins-1999"), InlineData("bluford-1992", "jemison-1987"), InlineData("collins-1999", "bluford-1978")]
    public void Tells_different_people_apart(string a, string b) => Assert.True(FaceEncoder.Similarity(Code(a), Code(b)) < FaceJudge.SamePersonTurned);

    [Fact] public void Sees_no_face_in_an_empty_room()
    {
        var px = new byte[640 * 480 * 4]; for (int i = 0; i < px.Length; i++) px[i] = (byte)(90 + i / 4 % 640 / 8);
        Assert.False(n.Reader.Read(new Frame(px, 640, 480), default, []).Look.HasFace);
    }
    [Fact] public void Mirroring_a_photo_flips_the_turn()
    {
        var f = Load("collins-1999"); var m = new byte[f.Pixels.Length];
        for (int y = 0; y < f.Height; y++) for (int x = 0; x < f.Width; x++) Array.Copy(f.Pixels, (y * f.Width + x) * 4, m, (y * f.Width + f.Width - 1 - x) * 4, 4);
        double a = n.Reader.All(f)[0].Turn, b = n.Reader.All(new Frame(m, f.Width, f.Height))[0].Turn; Assert.Equal(a, -b, .08);
    }
}

using System.Text.Json;
using YoursRemotely.Core;
using Xunit;

namespace YoursRemotely.Tests;

public sealed class EffectTests
{
    private static readonly Catalog Catalog = Catalog.Load();
    private static readonly Dictionary<string, string[]> Cases = JsonSerializer.Deserialize<Dictionary<string, string[]>>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "effect-inputs.json")))!;

    private static bool Accepts(string kind, object config) =>
        Catalog.Validate(new(kind, JsonSerializer.SerializeToElement(config), Catalog.Interactions[kind].Duration.Default));

    [Fact]
    public void BrowserAcceptsOnlySingleHttpsDestinations()
    {
        foreach (var url in Cases["allowedUrls"])
        {
            Assert.True(Accepts("open_tab", new { url }));
            Assert.True(WebDestination.TryParse(url, out var address));
            Assert.Equal("https", address?.Scheme);
        }
        foreach (var url in Cases["rejectedUrls"])
        {
            Assert.False(Accepts("open_tab", new { url }));
            Assert.False(WebDestination.TryParse(url, out _));
        }
        Assert.False(Accepts("open_tab", new { url = "https://example.org/", arguments = "other" }));
        Assert.False(Accepts("open_tab", new { url = "https://example.org/" + new string('a', 500) }));
    }

    [Fact]
    public void BoundedPixelsRoundTripAndImageFilesAreNeverAcceptedOnTheWire()
    {
        foreach (var image in Cases["rejectedImages"])
            Assert.False(Accepts("image_overlay", new { image, opacity = 30 }), image);
        var rgba = new byte[Watermark.MaxSide * Watermark.MaxSide * 4];
        rgba[0] = 170;
        rgba[^1] = 50;
        var encoded = Watermark.Encode(1024, 1024, rgba);
        var picture = Assert.IsType<Watermark>(Watermark.Decode(encoded));
        Assert.Equal(1024, picture.Width);
        Assert.Equal(1024, picture.Height);
        Assert.True(picture.Pixels.AsSpan().SequenceEqual(rgba));
        Assert.True(Accepts("image_overlay", new { image = encoded, opacity = 70 }));
        Assert.False(Accepts("image_overlay", new { image = encoded, opacity = 71 }));
        Assert.False(Accepts("image_overlay", new { image = encoded, opacity = 0 }));
        Assert.False(Accepts("image_overlay", new { image = encoded, opacity = 30, path = "other" }));
        Assert.Null(Watermark.Encode(1025, 1, new byte[4100]));
        Assert.Null(Watermark.Encode(1024, 1024, [1]));
        new Random(7).NextBytes(rgba);
        Assert.Null(Watermark.Encode(1024, 1024, rgba));
    }

    [Fact]
    public void MessIsScopedAndSeparatesLettersAccentsDigitsAndWhitespace()
    {
        Assert.True(Accepts("keyboard_mess", new { scope = "practice" }));
        Assert.False(Accepts("keyboard_mess", new { scope = "other" }));
        Assert.False(Accepts("keyboard_mess", new { scope = "practice", keys = "x" }));
        for (var i = 0; i < 80; i++)
        {
            const string sample = "aB8łŹ \r\n\t💖; 1️⃣";
            var text = KeyboardMess.Transform(sample);
            Assert.InRange(text[0], 'a', 'z');
            Assert.InRange(text[1], 'A', 'Z');
            Assert.InRange(text[2], '0', '9');
            Assert.Contains(text[3], "ąćęłńóśźż");
            Assert.Contains(text[4], "ĄĆĘŁŃÓŚŹŻ");
            Assert.Equal(sample[5..], text[5..]);
            for (var j = 0; j < 5; j++) Assert.NotEqual(sample[j], text[j]);
            Assert.Contains(KeyboardMess.Transform("a\u0328"), "ąćęłńóśźż");
        }
    }
}

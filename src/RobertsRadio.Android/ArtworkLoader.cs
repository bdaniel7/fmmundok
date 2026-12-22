using Android.Graphics;

namespace RobertsRadio.Android;

/// <summary>
/// Loads the station artwork URI reported by netRemote.play.info.graphicUri. The radio only
/// returns a URL, not the image bytes, so the phone fetches it directly.
/// </summary>
static class ArtworkLoader
{
  static readonly HttpClient client = new() { Timeout = TimeSpan.FromSeconds(5) };

    public static async Task<Bitmap?> LoadAsync(string? uri)
    {
        if (string.IsNullOrWhiteSpace(uri) ||
            !Uri.TryCreate(uri, UriKind.Absolute, out var parsed) ||
            parsed.Scheme is not ("http" or "https"))
            return null;

        try
        {
            using var response = await client.GetAsync(parsed);
            if (!response.IsSuccessStatusCode) return null;
            await using var stream = await response.Content.ReadAsStreamAsync();
            return await BitmapFactory.DecodeStreamAsync(stream);
        }
        catch
        {
            // Artwork is optional: keep the placeholder if the URL is unreachable.
            return null;
        }
    }
}

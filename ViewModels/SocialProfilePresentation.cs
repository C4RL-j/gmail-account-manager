namespace GoogleAccountManager.ViewModels;

internal static class SocialProfilePresentation
{
    public static string IconKey(string? platform) => platform switch
    {
        "YouTube" => "YouTubeIcon", "Facebook" => "FacebookIcon", "Instagram" => "InstagramIcon",
        "TikTok" => "TikTokIcon", _ => "LinkIcon"
    };
}

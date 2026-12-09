using System;
using GoogleAccountManager.ViewModels;

namespace GoogleAccountManager.Models;

public sealed class NavigationItem
{
    public NavigationItem(string title, string iconKey, PageViewModel page)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(iconKey);
        ArgumentNullException.ThrowIfNull(page);

        Title = title;
        IconKey = iconKey;
        Page = page;
    }

    public string Title { get; }

    public string IconKey { get; }

    public PageViewModel Page { get; }
}

using Granary.Core.Api;
using Granary.Core.Api.Admin;

namespace Granary.Core.ViewModels.Admin;

public sealed partial class InsightReportsViewModel
{
    private Versioned<InsightLayout>? _layout;
    private bool _savingLayout;
    private int _layoutRead;

    public bool CanPin => Active && _layout is not null && !_savingLayout;
    public bool Placed(string id) => Active && _layout?.Value.Placed(id) == true;

    public async Task ReadLayoutAsync()
    {
        if (!Active || _actor is not { } actor || _page is null || _savingLayout)
        {
            return;
        }
        var token = _page.Token;
        int read = ++_layoutRead;
        _layout = null;
        try
        {
            var result = await api.ReadLayoutAsync(actor, token);
            if (read == _layoutRead && Active && !token.IsCancellationRequested)
            {
                var layout = result.Value.Layout is null ? InsightLayout.Default() : result.Value;
                if (layout.Valid && result.Version.StartsWith('"'))
                {
                    _layout = new(layout, result.Version);
                }
            }
        }
        catch (Exception ex) when (AdminFailures.IsExpected(ex) || token.IsCancellationRequested)
        {
            // An older server may provide reports without a versioned dashboard.
        }
    }

    public async Task<bool> PinAsync(string id, string range)
    {
        if (!CanPin || _actor is not { } actor || _page is null || _layout is not { } current ||
            current.Value.Append(id, range) is not { } update)
        {
            return false;
        }
        var token = _page.Token;
        _savingLayout = true;
        _layout = null;
        try
        {
            await api.SaveLayoutAsync(actor, current.Version, update, token);
            if (token.IsCancellationRequested || !Active)
            {
                return false;
            }
            // Read the committed layout back before offering another save. A failed or conflicting write
            // leaves additions disabled until a fresh read, never overwriting another client's edits.
            _savingLayout = false;
            await ReadLayoutAsync();
            return !token.IsCancellationRequested && Placed(id);
        }
        catch (Exception ex) when (AdminFailures.IsExpected(ex) || token.IsCancellationRequested)
        {
            return false;
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                _savingLayout = false;
            }
        }
    }
    // The native dashboard already has its two leaderboards. Read only extra Insights cards. The pinned
    // window applies to the whole server and charts sharing a window also share a single report.
    public async Task<InsightSection[]> DashboardAsync()
    {
        if (_page is null || !Active || _actor is not { } actor)
        {
            return [];
        }
        var token = _page.Token;
        await ReadLayoutAsync();
        if (token.IsCancellationRequested || !Active || _layout is not { } saved)
        {
            return [];
        }
        var sections = new List<InsightSection>();
        var loaded = new Dictionary<(bool Library, string Range), InsightReport>();
        foreach (var (id, range, view) in saved.Value.Widgets().DistinctBy(w => w.Id))
        {
            if (id is "top-titles" or "top-profiles")
            {
                continue;
            }
            bool library = id == "insights-library-coverage";
            if (!loaded.TryGetValue((library, range), out var report))
            {
                var filters = new InsightFilters(range, Zone, null, null, null, null);
                try
                {
                    report = library
                        ? InsightPresentation.Library(await api.LibraryAsync(actor, filters.Query(false), token), time.LocalTimeZone)
                        : InsightPresentation.Playback(await api.PlaybackAsync(actor, filters.Query(false), token), time.LocalTimeZone, filters);
                }
                catch (Exception ex) when (AdminFailures.IsExpected(ex) || token.IsCancellationRequested)
                {
                    report = InsightReport.Empty;
                }
                if (token.IsCancellationRequested || !Active)
                {
                    return [];
                }
                loaded.Add((library, range), report);
            }
            if (report.Sections.FirstOrDefault(section => section.WidgetId == id) is not { } card)
            {
                continue;
            }
            if (card.Plots is { Length: > 0 } plots)
            {
                var selected = view switch
                {
                    "watch_time" => plots.FirstOrDefault(plot => plot.Unit == InsightUnit.WatchTime),
                    "media" when id == "insights-plays" => plots.ElementAtOrDefault(1),
                    _ => null,
                };
                card = card with { Plots = [selected ?? plots[0]] };
            }
            sections.Add(card with { Title = card.Title + " · " + Texts.AppText.Get($"web.admin.insights.range.{range}") });
        }
        return [.. sections];
    }
}

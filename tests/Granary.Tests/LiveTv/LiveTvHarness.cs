using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using System.Web;
using Granary.Core.Api.Images;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.LiveTv.Watch;
using Granary.Core.ViewModels.LiveTv;
using Granary.Tests.Browse;
using Granary.Tests.Fakes;
using Granary.Tests.Profiles;
using Granary.Tests.Settings;

namespace Granary.Tests.LiveTv;

/// <summary>
/// A ready session on a server with Live TV. <see cref="Channels"/> is the lineup: every read of what is on now answers from it,
/// filtered as the server does, so a test changes the lineup and sees what the page makes of it.
/// </summary>
internal sealed class LiveTvHarness : IDisposable
{
    public const string Capabilities = "api/v2/tv/capabilities";
    public const string OnNow = "api/v2/tv/on-now";
    public const string ChannelsPath = "api/v2/tv/channels";
    public const string Guide = "api/v2/tv/guide";
    public const string Collections = "api/v2/tv/collections";
    public const string Groups = "api/v2/tv/groups";

    private readonly string _folder = Directory.CreateTempSubdirectory("granary-live-tv-").FullName;

    public LiveTvHarness()
    {
        Library.Answer(Capabilities, TvPayloads.Available);
        Library.Silo.OnUrl(HttpMethod.Get, Collections, (_, _) => Named(CollectionList));
        Library.Silo.OnUrl(HttpMethod.Get, Groups, (_, _) => Named(GroupList));
        Library.Silo.OnUrl(HttpMethod.Get, OnNow, (url, token) => AnswerAsync(url, token));
        Library.Silo.OnUrl(HttpMethod.Get, ChannelsPath, (url, _) => ChannelsOf(url)());
        Library.Silo.OnUrl(HttpMethod.Get, Guide, (url, _) => InsteadOfGuide.TryDequeue(out var instead) ? instead() : ScriptedSilo.Json(HttpStatusCode.OK, GuideOf(url))());
        Settings.Set(LiveTvTimeZone.Key, "\"UTC\"");
        Changes = new LiveTvChanges(new ImmediateDispatcher());
        Api = new LiveTvApi(Library.Silo.Http);
        Feature = new LiveTvFeature(Library.Session, Api, Changes, Clock, Library.Logs.For<LiveTvFeature>());
        TimeZone = new LiveTvTimeZone(Settings, Library.Logs.For<LiveTvTimeZone>());
        Choices = NewChoices();
        OpenOnNow();
        ServerClock = new LiveTvClock(Clock);
        LastChannel = new LastTvChannel(Settings, Library.Logs.For<LastTvChannel>());
    }

    public LibraryHarness Library { get; } = new();

    public ManualTimeProvider Clock => Library.Clock;

    public DateTimeOffset Now => Clock.GetUtcNow();

    public FakeProfileSettings Settings { get; } = new();

    public LiveTvApi Api { get; }

    public LiveTvChanges Changes { get; }

    public LiveTvFeature Feature { get; }

    public LiveTvTimeZone TimeZone { get; }

    public LiveTvChoices Choices { get; }

    public LiveTvClock ServerClock { get; }

    public LastTvChannel LastChannel { get; }

    /// <summary>The lineup's channels, as items of what is on now.</summary>
    public List<Entry> Channels { get; } = [];

    /// <summary>Which channels each collection holds.</summary>
    public Dictionary<string, string[]> Members { get; } = [];

    public string Revision { get; set; } = TvPayloads.Revision;

    public string CollectionList { get; set; } = TvPayloads.Collections(0);

    public string GroupList { get; set; } = TvPayloads.NoGroups;

    /// <summary>While set, reads of what is on now wait for it.</summary>
    public TaskCompletionSource? Gate { get; set; }

    /// <summary>What reads of what is on now answer instead, one after the other.</summary>
    public Queue<Func<Task<HttpResponseMessage>>> Instead { get; } = [];

    /// <summary>What reads of the guide answer instead, one after the other.</summary>
    public Queue<Func<Task<HttpResponseMessage>>> InsteadOfGuide { get; } = [];

    /// <summary>More members of every answer, a partial search say.</summary>
    public string More { get; set; } = "";

    public string ChoicesPath => Path.Combine(_folder, "live-tv.json");

    public LiveTvChoices NewChoices() => new(ChoicesPath, Library.Session, Library.Logs.For<LiveTvChoices>());

    /// <summary>What a next start would find saved.</summary>
    public LiveTvChoice NewChoicesOnceSaved()
    {
        Choices.Saving.Wait(TimeSpan.FromSeconds(10));
        return NewChoices().Current;
    }

    public LiveTvViewModel Create() => new(Library.Session, Api, Feature, Changes, ServerClock, TimeZone, Choices, LastChannel,
        new ChannelOpener(Library.Navigation), new ImageParameterCache(new ImagesApi(Library.Silo.Http), Library.Logs.For<ImageParameterCache>()), Library.Navigation, new ImmediateDispatcher(), Clock,
        Library.Logs.For<LiveTvViewModel>());

    /// <summary>The page opens on the guide; most tests are about what is on now.</summary>
    public void OpenOnNow() => Choices.Remember(choice => choice with { View = LiveTvView.OnNow });

    /// <summary>Another profile of the session, which chose On Now as well.</summary>
    public void SwitchProfile(string id)
    {
        Library.Session.ProfileId = id;
        OpenOnNow();
    }

    /// <summary>The page, open, with everything it reads at first read.</summary>
    public async Task<LiveTvViewModel> OpenAsync()
    {
        var page = Create();
        await page.ActivateAsync();
        await SettleAsync(page);
        return page;
    }

    /// <summary>Waits for the lists' reads under way.</summary>
    public static async Task SettleAsync(LiveTvViewModel page)
    {
        await page.Reloading;
        foreach (var list in page.Shelves.Select(shelf => shelf.List).Append(page.List).OfType<OnNowList>().ToList())
        {
            await list.Reading;
        }
        for (int round = 0; round < 4 && page.Guide is { } guide; round++)
        {
            await guide.Opening;
            await guide.Reading;
        }
    }

    /// <summary>Channels c1, c2, … each with an hour's program that started ten minutes ago.</summary>
    public void Fill(int count)
    {
        for (int number = 1; number <= count; number++)
        {
            Channels.Add(new Entry($"c{number}", On(number)));
        }
    }

    public string On(int number, bool favorite = false, int endsInMinutes = 50) => TvPayloads.Item(
        TvPayloads.Channel($"c{number}", $"Channel {number}", $"{number}", favorite),
        TvPayloads.Program($"p{number}", $"Program {number}", Now.AddMinutes(-10), Now.AddMinutes(endsInMinutes)),
        TvPayloads.Program($"n{number}", $"Next {number}", Now.AddMinutes(endsInMinutes), Now.AddMinutes(endsInMinutes + 30)));

    /// <summary>The queries of the reads of what is on now, or of <paramref name="path"/>, without the pictures' widths.</summary>
    public List<string> Asked(string path = OnNow) => [.. Library.Queries(path).Select(query => string.Join('&', query.Split('&').Where(part => !part.Contains("_width"))))];

    public void Dispose()
    {
        // A save still on its way would write into the folder as it goes.
        Choices.Saving.Wait(TimeSpan.FromSeconds(10));
        Directory.Delete(_folder, recursive: true);
    }

    // Every list of one lineup names the same revision.
    private Task<HttpResponseMessage> Named(string list) => ScriptedSilo.Json(HttpStatusCode.OK, list.Replace(TvPayloads.Revision, Revision))();

    private async Task<HttpResponseMessage> AnswerAsync(Uri url, CancellationToken token)
    {
        if (Gate is { } gate)
        {
            await gate.Task.WaitAsync(token);
        }
        if (Instead.TryDequeue(out var instead))
        {
            return await instead();
        }
        var query = HttpUtility.ParseQueryString(url.Query);
        var matching = Matching(url);
        int offset = int.TryParse(query["offset"], out int o) ? o : 0;
        int limit = int.TryParse(query["limit"], out int l) ? l : 50;
        if (query["around"] is { } around)
        {
            int at = matching.FindIndex(entry => entry.Id == around);
            if (at < 0)
            {
                return await ScriptedSilo.Problem(404, "not_found")();
            }
            offset = Math.Clamp(at - (limit / 2), 0, Math.Max(0, matching.Count - limit));
        }
        if (query["from_number"] is { } number)
        {
            // The channels are numbered in their order.
            int at = matching.FindIndex(entry => int.Parse(entry.Id.AsSpan(1), CultureInfo.InvariantCulture) >= double.Parse(number, CultureInfo.InvariantCulture));
            offset = at < 0 ? Math.Max(0, matching.Count - 1) : at;
        }
        return await ScriptedSilo.Json(HttpStatusCode.OK, TvPayloads.OnNowPage(matching.Skip(offset).Take(limit).Select(entry => entry.Json), Now, offset,
            matching.Count, Revision, More))();
    }

    // A count, or the one channel asked for with its place.
    private Func<Task<HttpResponseMessage>> ChannelsOf(Uri url)
    {
        var matching = Matching(url);
        if (HttpUtility.ParseQueryString(url.Query)["around"] is not { } around)
        {
            return ScriptedSilo.Json(HttpStatusCode.OK, TvPayloads.Count(matching.Count, Revision));
        }
        int at = matching.FindIndex(entry => entry.Id == around);
        return at < 0 ? ScriptedSilo.Problem(404, "not_found") : ScriptedSilo.Json(HttpStatusCode.OK, $$"""
            {"items": [{{ChannelOf(matching[at])}}], "page": {"has_more": false}, "lineup_revision": "{{Revision}}", "position": {"offset": {{at}}, "total": {{matching.Count}} } }
            """);
    }

    // The channels' next hours: a program every hour on the hour.
    private string GuideOf(Uri url)
    {
        var query = HttpUtility.ParseQueryString(url.Query);
        var (start, end) = (At(query["start"]!), At(query["end"]!));
        var matching = Matching(url);
        int offset = int.TryParse(query["offset"], out int o) ? o : 0;
        var rows = matching.Skip(offset).Take(int.Parse(query["limit"]!, CultureInfo.InvariantCulture)).Select(entry => (entry, Cells: TvPayloads.HourlyCells(entry.Id, start, end)));
        return $$"""
            {"items": [{{string.Join(", ", rows.Select(row => $$"""{"channel": {{ChannelOf(row.entry)}}, "cells": [{{row.Cells}}]}"""))}}], "page": {"has_more": false},
             "start": "{{query["start"]}}", "end": "{{query["end"]}}", "lineup_revision": "{{Revision}}", "server_time": "{{TvPayloads.Iso(Now)}}", "timezone": "UTC", "utc_offsets": [],
             "position": {"offset": {{offset}}, "total": {{matching.Count}} }{{More}} }
            """;

        static DateTimeOffset At(string instant) => DateTimeOffset.Parse(instant, CultureInfo.InvariantCulture);
    }

    private static string ChannelOf(Entry entry) => JsonNode.Parse(entry.Json)!["channel"]!.ToJsonString();

    private List<Entry> Matching(Uri url)
    {
        var query = HttpUtility.ParseQueryString(url.Query);
        IEnumerable<Entry> all = Channels;
        if (query["channel_id"] is { } id)
        {
            all = all.Where(entry => entry.Id == id);
        }
        if (query["favorites_only"] == "true")
        {
            all = all.Where(entry => entry.Json.Contains("\"favorite\": true"));
        }
        if (query["collection_id"] is { } collection)
        {
            all = all.Where(entry => Members.GetValueOrDefault(collection, []).Contains(entry.Id));
        }
        if (query["group"] is { } group)
        {
            all = all.Where(entry => entry.Json.Contains($"\"group\": \"{group}\""));
        }
        if (query["uncollected"] == "true")
        {
            all = all.Where(entry => !Members.Values.Any(members => members.Contains(entry.Id)));
        }
        if (query["q"] is { } search)
        {
            all = all.Where(entry => entry.Json.Contains(search, StringComparison.OrdinalIgnoreCase));
        }
        return [.. all];
    }

    /// <summary>One channel with what it shows.</summary>
    internal sealed record Entry(string Id, string Json);
}

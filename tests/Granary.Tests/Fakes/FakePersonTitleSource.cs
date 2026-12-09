using Granary.Core.Api.Catalog;
using Granary.Core.People;

namespace Granary.Tests.Fakes;

/// <summary>A source of a person's titles outside the library: not available until a test says so, and it counts what it is asked.</summary>
internal sealed class FakePersonTitleSource : IPersonTitleSource
{
    public bool IsAvailable { get; set; }

    public IReadOnlyList<PersonTitle> Titles { get; set; } = [];

    /// <summary>What every listing waits for first; done at once unless a test holds it back.</summary>
    public Task Gate { get; set; } = Task.CompletedTask;

    /// <summary>The people whose titles were asked for.</summary>
    public List<Person> Asked { get; } = [];

    public ValueTask<bool> IsAvailableAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult(IsAvailable);

    public async Task<IReadOnlyList<PersonTitle>> ListAsync(Person person, CancellationToken cancellationToken = default)
    {
        Asked.Add(person);
        await Gate.WaitAsync(cancellationToken);
        return Titles;
    }
}

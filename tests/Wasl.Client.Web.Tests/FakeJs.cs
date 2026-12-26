using Microsoft.JSInterop;

namespace Wasl.Client.Web.Tests;

/// <summary>Appel reçu par le faux module JavaScript.</summary>
internal sealed record JsCall(string Function, object?[] Args);

/// <summary>Faux module JavaScript : répond selon la fonction appelée et garde la liste des appels.</summary>
internal sealed class FakeJsModule : IJSObjectReference
{
    public List<JsCall> Calls { get; } = [];

    public Dictionary<string, Func<object?[], object?>> Handlers { get; } = [];

    public int Disposed { get; private set; }

    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
    {
        var arguments = args ?? [];
        Calls.Add(new JsCall(identifier, arguments));
        var result = Handlers.TryGetValue(identifier, out var handler) ? handler(arguments) : null;
        return ValueTask.FromResult(result is null ? default! : (TValue)result);
    }

    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
        InvokeAsync<TValue>(identifier, args);

    public ValueTask DisposeAsync()
    {
        Disposed++;
        return ValueTask.CompletedTask;
    }
}

/// <summary>Faux navigateur : "import" renvoie le faux module, ou échoue si <see cref="ImportError"/> est renseignée.</summary>
internal sealed class FakeJsRuntime(FakeJsModule module) : IJSRuntime
{
    public List<string> Imports { get; } = [];

    public Exception? ImportError { get; set; }

    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
    {
        if (identifier != "import")
        {
            throw new InvalidOperationException($"Appel inattendu : {identifier}");
        }

        Imports.Add((string)args![0]!);
        if (ImportError is not null)
        {
            throw ImportError;
        }

        return ValueTask.FromResult((TValue)(object)module);
    }

    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
        InvokeAsync<TValue>(identifier, args);
}

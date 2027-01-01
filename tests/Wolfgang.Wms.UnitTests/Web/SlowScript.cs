// Copyright (c) Chris Wolfgang. All rights reserved. SPDX-License-Identifier: LicenseRef-TBD

using Microsoft.JSInterop;

namespace Wolfgang.Wms.UnitTests.Web;

/// <summary>
/// The browser side of the scan listener, as one object that plays the runtime, the imported module and the attached
/// listener: it records every call and completes <c>attach</c> only when the test says so.
/// </summary>
internal sealed class SlowScript : IJSRuntime, IJSObjectReference
{
    /// <summary>
    /// The identifiers called, in order; <c>dispose</c> for a released reference.
    /// </summary>
    public List<string> Calls { get; } = [];



    /// <summary>
    /// Completes the <c>attach</c> call.
    /// </summary>
    public TaskCompletionSource<IJSObjectReference> Attached { get; } = new();



    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
    {
        return InvokeAsync<TValue>(identifier, CancellationToken.None, args);
    }



    public async ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
    {
        Calls.Add(identifier);
#pragma warning disable VSTHRD003 // The test controls when attach completes; the task is ours.
        object? result = identifier switch
        {
            "import" => this,
            "attach" => await Attached.Task,
            _ => null,
        };
#pragma warning restore VSTHRD003
        return result is TValue value ? value : default!;
    }



    public ValueTask DisposeAsync()
    {
        Calls.Add("dispose");
        return ValueTask.CompletedTask;
    }
}

// --------------------------------------------------------------------------
// Gurux Ltd
//
// Copyright (c) Gurux Ltd.
//
// This file is part of Gurux Device Framework.
//
// Commit: $Format:%H$
// Date:   $Format:%cI$
//
// This software is available under either of the following licenses:
//
// 1. GNU General Public License, version 2 only (GPL-2.0-only).
//    See the LICENSE file included with this distribution.
//
// 2. A commercial license granted by Gurux Ltd under a separate written
//    agreement. Use under this option requires a valid commercial license
//    and is governed by the terms of that agreement.
//
// If you have not obtained a commercial license from Gurux Ltd,
// use of this software is governed by GPL-2.0-only.
//
// Commercial licensing: https://www.gurux.fi/
//
// SPDX-License-Identifier: GPL-2.0-only OR LicenseRef-Gurux-Commercial
// --------------------------------------------------------------------------

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Gurux.UI.Components.TestDiff;

/// <summary>
/// Compares text or hexadecimal bytes, highlighting changes and showing byte offsets in hex mode.
/// Hex input accepts compact bytes, whitespace, colon/hyphen separators and optional 0x prefixes.
/// </summary>
/// <example>
/// <code>
/// &lt;GXTextDiff Hex="true" @bind-OriginalText="original" @bind-ChangedText="changed" /&gt;
/// </code>
/// </example>
public partial class GXTextDiff
{
    /// <summary>Gets or sets the original text or hex bytes.</summary>
    [Parameter] public string? OriginalText { get; set; }
    /// <summary>Notifies the parent when the original input is edited, restored or normalised.</summary>
    [Parameter] public EventCallback<string?> OriginalTextChanged { get; set; }
    /// <summary>Gets or sets the changed text or hex bytes.</summary>
    [Parameter] public string? ChangedText { get; set; }
    /// <summary>Notifies the parent when the changed input is edited, restored or normalised.</summary>
    [Parameter] public EventCallback<string?> ChangedTextChanged { get; set; }
    /// <summary>Gets or sets the original input heading.</summary>
    [Parameter] public string? OriginalTitle { get; set; } = "Original text";
    /// <summary>Gets or sets the changed input heading.</summary>
    [Parameter] public string? ChangedTitle { get; set; } = "Changed text";
    /// <summary>Gets or sets whether to parse inputs as bytes before comparing them.</summary>
    [Parameter] public bool Hex { get; set; }
    /// <summary>Notifies the parent when the comparison mode changes.</summary>
    [Parameter] public EventCallback<bool> HexChanged { get; set; }
    /// <summary>Enables explicit saving and initial restoration through IGXLocalStorage.</summary>
    [Parameter] public bool Save { get; set; }
    /// <summary>Prefixes stored keys. An empty prefix uses Hex, OriginalText and ChangedText directly.</summary>
    [Parameter] public string StorageKey { get; set; } = "GXTextDiff";

    private readonly string _id = "gx-diff-" + Guid.NewGuid().ToString("N");
    private GXTextDiffEngine.Result? _comparison;
    private string? _error;
    private string? _storageError;
    private string? DisplayError => _error ?? _storageError;
    private (string? Original, string? Changed, bool Hex)? _lastInput;
    private long _revision;
    private bool _saving;

    /// <summary>Restores saved input only when no explicit input was supplied.</summary>
    protected override async Task OnInitializedAsync()
    {
        if (!Save || OriginalText != null || ChangedText != null) return;
        var storage = Services.GetService<IGXLocalStorage>();
        if (storage == null) return;
        long revision = _revision;
        string prefix = StorageKey;
        string originalKey = Key("OriginalText"), changedKey = Key("ChangedText"), hexKey = Key("Hex");
        try
        {
            var original = await storage.GetValueAsync(originalKey);
            var changed = await storage.GetValueAsync(changedKey);
            var hex = await storage.GetValueAsync(hexKey);
            // Do not replace input supplied while an asynchronous read was pending.
            if (OriginalText != null || ChangedText != null || revision != _revision || prefix != StorageKey) return;
            OriginalText = original;
            ChangedText = changed;
            if (bool.TryParse(hex, out var mode)) Hex = mode;
            if (original != null) await OriginalTextChanged.InvokeAsync(original);
            if (changed != null) await ChangedTextChanged.InvokeAsync(changed);
            if (bool.TryParse(hex, out mode)) await HexChanged.InvokeAsync(mode);
        }
        catch (Exception ex)
        {
            _storageError = "Unable to restore the saved comparison: " + ex.Message;
        }
    }

    /// <summary>Updates the cached comparison when input or mode changes.</summary>
    protected override void OnParametersSet() => Compare();

    private void Compare()
    {
        var input = (OriginalText, ChangedText, Hex);
        if (_lastInput == input) return;
        ++_revision;
        _lastInput = input;
        _comparison = null;
        _error = null;
        try { _comparison = GXTextDiffEngine.Compare(OriginalText, ChangedText, Hex); }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException)
        {
            _error = ex.Message;
        }
    }

    private async Task ChangeOriginalAsync(ChangeEventArgs args)
    {
        _storageError = null;
        OriginalText = args.Value?.ToString();
        Compare();
        await OriginalTextChanged.InvokeAsync(OriginalText);
    }

    private async Task ChangeChangedAsync(ChangeEventArgs args)
    {
        _storageError = null;
        ChangedText = args.Value?.ToString();
        Compare();
        await ChangedTextChanged.InvokeAsync(ChangedText);
    }

    private async Task ChangeHexAsync(ChangeEventArgs args)
    {
        _storageError = null;
        Hex = args.Value is true;
        Compare();
        await HexChanged.InvokeAsync(Hex);
    }

    private string Key(string name) => string.IsNullOrEmpty(StorageKey) ? name : StorageKey + ":" + name;

    private async Task PersistAsync()
    {
        if (_saving) return;
        _storageError = null;
        Compare();
        if (_error != null) return;
        _saving = true;
        long revision = _revision;
        bool hex = Hex;
        string prefix = StorageKey;
        string originalKey = Key("OriginalText"), changedKey = Key("ChangedText"), hexKey = Key("Hex");
        try
        {
            var storage = Services.GetService<IGXLocalStorage>()
                ?? throw new InvalidOperationException("Register IGXLocalStorage to save comparisons.");
            var original = hex ? GXTextDiffEngine.NormalizeHex(OriginalText) : OriginalText;
            var changed = hex ? GXTextDiffEngine.NormalizeHex(ChangedText) : ChangedText;
            await storage.SetValueAsync(originalKey, original ?? "");
            await storage.SetValueAsync(changedKey, changed ?? "");
            await storage.SetValueAsync(hexKey, hex.ToString());
            if (revision != _revision || prefix != StorageKey) return;
            OriginalText = original;
            ChangedText = changed;
            Compare();
            await OriginalTextChanged.InvokeAsync(original);
            await ChangedTextChanged.InvokeAsync(changed);
        }
        catch (Exception ex)
        {
            _storageError = "Unable to save the comparison: " + ex.Message;
        }
        finally
        {
            _saving = false;
        }
    }
}

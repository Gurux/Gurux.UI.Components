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

using System.Globalization;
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
    [Parameter] public string? OriginalTitle { get; set; } = Properties.Resources.TextDiffOriginalTitle;

    /// <summary>Gets or sets the changed input heading.</summary>
    [Parameter] public string? ChangedTitle { get; set; } = Properties.Resources.TextDiffChangedTitle;

    /// <summary>Gets or sets whether to parse inputs as bytes before comparing them.</summary>
    [Parameter] public bool Hex { get; set; }

    /// <summary>Notifies the parent when the comparison mode changes.</summary>
    [Parameter] public EventCallback<bool> HexChanged { get; set; }

    /// <summary>Enables explicit saving and initial restoration through IGXLocalStorage.</summary>
    [Parameter] public bool Save { get; set; }

    /// <summary>Prefixes stored keys. An empty prefix uses Hex, OriginalText and ChangedText directly.</summary>
    [Parameter] public string StorageKey { get; set; } = "GXTextDiff";

    /// <summary>Identifies this component instance so labels target the correct text areas.</summary>
    private readonly string _id = "gx-diff-" + Guid.NewGuid().ToString("N");

    /// <summary>Stores the most recent successful comparison markup.</summary>
    private GXTextDiffEngine.Result? _comparison;

    /// <summary>Contains a parsing or comparison error for the current inputs.</summary>
    private string? _error;

    /// <summary>Contains the most recent storage failure until the input changes or saving is retried.</summary>
    private string? _storageError;

    /// <summary>Gets the comparison error, falling back to the latest storage error.</summary>
    private string? DisplayError => _error ?? _storageError;

    /// <summary>Tracks the input values used to avoid repeating an unchanged comparison.</summary>
    private (string? Original, string? Changed, bool Hex)? _lastInput;

    /// <summary>Counts input revisions to avoid overwriting edits after asynchronous storage operations.</summary>
    private long _revision;

    /// <summary>Indicates that a save operation is in progress to prevent overlapping writes.</summary>
    private bool _saving;

    /// <summary>Restores saved input only when no explicit input was supplied.</summary>
    /// <returns>A task that completes after restoration and parent notifications finish.</returns>
    protected override async Task OnInitializedAsync()
    {
        if (!Save || OriginalText != null || ChangedText != null)
        {
            return;
        }
        var storage = Services.GetService<IGXLocalStorage>();
        if (storage == null)
        {
            return;
        }
        long revision = _revision;
        string prefix = StorageKey;
        string originalKey = Key("OriginalText"), changedKey = Key("ChangedText"), hexKey = Key("Hex");
        try
        {
            var original = await storage.GetValueAsync(originalKey);
            var changed = await storage.GetValueAsync(changedKey);
            var hex = await storage.GetValueAsync(hexKey);
            // Do not replace input supplied while an asynchronous read was pending.
            if (OriginalText != null || ChangedText != null || revision != _revision || prefix != StorageKey)
            {
                return;
            }
            OriginalText = original;
            ChangedText = changed;
            if (bool.TryParse(hex, out var mode))
            {
                Hex = mode;
            }
            if (original != null)
            {
                await OriginalTextChanged.InvokeAsync(original);
            }
            if (changed != null)
            {
                await ChangedTextChanged.InvokeAsync(changed);
            }
            if (bool.TryParse(hex, out mode))
            {
                await HexChanged.InvokeAsync(mode);
            }
        }
        catch (Exception ex)
        {
            _storageError = string.Format(CultureInfo.CurrentCulture,
                Properties.Resources.TextDiffRestoreFailed, ex.Message);
        }
    }

    /// <summary>Updates the cached comparison when input or mode changes.</summary>
    protected override void OnParametersSet() => Compare();

    /// <summary>Refreshes the comparison for changed inputs and captures validation errors for display.</summary>
    private void Compare()
    {
        var input = (OriginalText, ChangedText, Hex);
        if (_lastInput == input)
        {
            return;
        }
        ++_revision;
        _lastInput = input;
        _comparison = null;
        _error = null;
        try
        {
            _comparison = GXTextDiffEngine.Compare(OriginalText, ChangedText, Hex);
        }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException)
        {
            _error = ex.Message;
        }
    }

    /// <summary>Updates the original input, recomputes differences and notifies the parent.</summary>
    /// <param name="args">The new input value supplied by the browser.</param>
    /// <returns>A task that completes after the parent notification.</returns>
    private async Task ChangeOriginalAsync(ChangeEventArgs args)
    {
        _storageError = null;
        OriginalText = args.Value?.ToString();
        Compare();
        await OriginalTextChanged.InvokeAsync(OriginalText);
    }

    /// <summary>Updates the changed input, recomputes differences and notifies the parent.</summary>
    /// <param name="args">The new input value supplied by the browser.</param>
    /// <returns>A task that completes after the parent notification.</returns>
    private async Task ChangeChangedAsync(ChangeEventArgs args)
    {
        _storageError = null;
        ChangedText = args.Value?.ToString();
        Compare();
        await ChangedTextChanged.InvokeAsync(ChangedText);
    }

    /// <summary>Updates the comparison mode and notifies the parent after recomputing differences.</summary>
    /// <param name="args">The new input value supplied by the browser.</param>
    /// <returns>A task that completes after the parent notification.</returns>
    private async Task ChangeHexAsync(ChangeEventArgs args)
    {
        _storageError = null;
        Hex = args.Value is true;
        Compare();
        await HexChanged.InvokeAsync(Hex);
    }

    /// <summary>Builds a storage key using the configured component prefix.</summary>
    /// <param name="name">The persisted value name, independent of the component prefix.</param>
    /// <returns>The unprefixed name when no prefix is configured; otherwise the prefix and name separated by a colon.</returns>
    private string Key(string name) => string.IsNullOrEmpty(StorageKey) ? name : StorageKey + ":" + name;

    /// <summary>Saves valid input and mode, normalizing hexadecimal bytes without replacing concurrent edits.</summary>
    /// <returns>A task that completes after saving and parent notifications, or after recording a storage error.</returns>
    private async Task PersistAsync()
    {
        if (_saving)
        {
            return;
        }
        _storageError = null;
        Compare();
        if (_error != null)
        {
            return;
        }
        _saving = true;
        long revision = _revision;
        bool hex = Hex;
        string prefix = StorageKey;
        string originalKey = Key("OriginalText"), changedKey = Key("ChangedText"), hexKey = Key("Hex");
        try
        {
            var storage = Services.GetService<IGXLocalStorage>()
                ?? throw new InvalidOperationException(Properties.Resources.TextDiffStorageRequired);
            var original = hex ? GXTextDiffEngine.NormalizeHex(OriginalText) : OriginalText;
            var changed = hex ? GXTextDiffEngine.NormalizeHex(ChangedText) : ChangedText;
            await storage.SetValueAsync(originalKey, original ?? "");
            await storage.SetValueAsync(changedKey, changed ?? "");
            await storage.SetValueAsync(hexKey, hex.ToString());
            if (revision != _revision || prefix != StorageKey)
            {
                return;
            }
            OriginalText = original;
            ChangedText = changed;
            Compare();
            await OriginalTextChanged.InvokeAsync(original);
            await ChangedTextChanged.InvokeAsync(changed);
        }
        catch (Exception ex)
        {
            _storageError = string.Format(CultureInfo.CurrentCulture,
                Properties.Resources.TextDiffSaveFailed, ex.Message);
        }
        finally
        {
            _saving = false;
        }
    }
}

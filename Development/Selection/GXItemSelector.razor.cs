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
using Gurux.UI.Components.Table;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Web.Virtualization;
using Microsoft.Extensions.DependencyInjection;

namespace Gurux.UI.Components.Selection;

/// <summary>Displays paged records with stable key-based multiple selection and caller-defined row content.</summary>
/// <typeparam name="TItem">The record type returned by the application's provider.</typeparam>
/// <remarks>Providers must apply inclusion and exclusion restrictions before paging and return the full matching count.</remarks>
public partial class GXItemSelector<TItem> : IDisposable
{
    /// <summary>Resolves the optional library notification service when no error callback is supplied.</summary>
    [Inject]
    private IServiceProvider Services { get; set; } = default!;

    /// <summary>Returns the authoritative relationship saved by the containing editor.</summary>
    [Parameter, EditorRequired]
    public Func<IList<TItem>> SelectedItems { get; set; } = default!;
    /// <summary>Extracts the stable persisted identity of a row.</summary>
    [Parameter, EditorRequired]
    public Func<TItem, object> ItemKey { get; set; } = default!;
    /// <summary>Executes the typed, filtered and bounded endpoint query.</summary>
    [Parameter, EditorRequired]
    public Func<GXRelationshipQuery<TItem>, ValueTask<ItemsProviderResult<TItem>>> ItemsProvider { get; set; } = default!;
    /// <summary>Renders the existing record details alongside the checkbox.</summary>
    [Parameter, EditorRequired]
    public RenderFragment<TItem> ItemContent { get; set; } = default!;
    /// <summary>Renders endpoint-specific controls in the table filter row, applying to both result segments.</summary>
    [Parameter]
    public RenderFragment? FilterContent { get; set; }
    /// <summary>Gets or sets the content of the data-column heading; defaults to the localized name label.</summary>
    [Parameter]
    public RenderFragment? HeaderContent { get; set; }
    /// <summary>Gets or sets whether to capture the initial selection before the first table query.</summary>
    /// <remarks>Disable this when an owner loads default selections asynchronously, then call InitializeAsync.</remarks>
    [Parameter]
    public bool AutoInitialize { get; set; } = true;
    /// <summary>Gets or sets the caller-authorized scope passed to the items provider.</summary>
    /// <remarks>The provider must enforce access rights independently of this display preference.</remarks>
    [Parameter]
    public bool ShowAllUserData { get; set; }
    /// <summary>Gets or sets the form that receives changes to RelationshipField, falling back to the cascading form.</summary>
    [Parameter]
    public EditContext? EditContext { get; set; }
    /// <summary>Notifies the caller after the authoritative selection identities change.</summary>
    [Parameter]
    public EventCallback SelectionChanged { get; set; }
    /// <summary>Reports a rejected selection change; otherwise uses the optional library notification service.</summary>
    [Parameter]
    public EventCallback<Exception> OnError { get; set; }
    /// <summary>Renders the wrapper's bulk-action menu entries inside the shared menu control.</summary>
    [Parameter]
    public RenderFragment? ButtonContent { get; set; }
    /// <summary>Gets or sets whether the containing editor prevents relationship mutation.</summary>
    [Parameter]
    public bool Disabled { get; set; }
    /// <summary>Gets or sets whether callbacks, rather than this component, mutate the relationship.</summary>
    [Parameter]
    public bool OwnerMutates { get; set; }
    /// <summary>Adds records when explicit owner mutation is enabled.</summary>
    [Parameter]
    public EventCallback<IEnumerable<TItem>> OnAdded { get; set; }
    /// <summary>Removes records when explicit owner mutation is enabled.</summary>
    [Parameter]
    public EventCallback<IEnumerable<TItem>> OnRemoved { get; set; }
    /// <summary>Identifies the owning edit model and relationship whose changes enable the Save command.</summary>
    [Parameter]
    public FieldIdentifier? RelationshipField { get; set; }
    /// <summary>Receives the containing form when a standalone collection has no explicit relationship owner.</summary>
    [CascadingParameter]
    private EditContext? FormContext { get; set; }
    /// <summary>Gets or sets the table page size, defaulting to the supported 20-row option and retaining dropdown changes.</summary>
    [Parameter]
    public int PageSize { get; set; } = 20;
    /// <summary>Notifies the owner when the user changes the number of rows per page.</summary>
    [Parameter]
    public EventCallback<int> PageSizeChanged { get; set; }
    /// <summary>Gets the last accepted combined matching count.</summary>
    public int TotalCount { get; private set; }

    /// <summary>Owns stable selection identities and the opening ordering snapshot.</summary>
    private GXRelationshipSelection<TItem>? _state;
    /// <summary>References the shared table's paging and refresh API.</summary>
    private GXTable<TItem>? _table;
    /// <summary>Contains only the currently displayed rows for page-scoped selection.</summary>
    private TItem[] _rows = [];
    /// <summary>Prevents overlapping user mutations and reentrant owner refreshes.</summary>
    private bool _changing;
    /// <summary>Tracks the current page so query changes restart from the beginning.</summary>
    private int _currentPage;
    /// <summary>Tracks the last observed selection so opening, paging and filtering do not mark the editor modified.</summary>
    private HashSet<object> _observedKeys = [];

    /// <inheritdoc />
    protected override void OnParametersSet()
    {
        if (AutoInitialize && _state == null)
        {
            InitializeState();
        }
    }

    /// <summary>Captures the current relationship without issuing a duplicate table request.</summary>
    private void InitializeState()
    {
        _state?.Dispose();
        _state = new GXRelationshipSelection<TItem>(SelectedItems, ItemKey);
        _state.Initialize();
        _observedKeys = SelectedItems().Select(ItemKey).ToHashSet();
    }

    /// <summary>Captures the initialized parent collection and loads the first page.</summary>
    /// <returns>A task completing when the first page has been loaded.</returns>
    public async Task InitializeAsync()
    {
        InitializeState();
        await RefreshDataAsync();
    }

    /// <summary>Refreshes the query after wrapper filters or explicit bulk operations change.</summary>
    /// <returns>A task completing when the matching first page has been loaded.</returns>
    public async Task RefreshDataAsync()
    {
        if (_changing || _state == null || _table == null)
        {
            return;
        }
        await NotifyRelationshipChangedAsync();
        _currentPage = 0;
        await InvokeAsync(StateHasChanged);
        await _table.RefreshDataAsync(true);
    }

    /// <summary>Retains the page-size dropdown choice and propagates two-way binding.</summary>
    /// <param name="pageSize">The number of rows chosen by the user.</param>
    /// <returns>The completion of the owner's page-size notification.</returns>
    private async Task SetPageSizeAsync(int pageSize)
    {
        PageSize = pageSize;
        await PageSizeChanged.InvokeAsync(pageSize);
    }

    /// <summary>Loads both matching segments and publishes only a noncancelled page.</summary>
    /// <param name="request">The table's bounded page and cancellation options.</param>
    /// <returns>The requested records and matching count.</returns>
    private async ValueTask<ItemsProviderResult<TItem>> GetItemsAsync(GXItemsProviderRequest request)
    {
        if (_state == null)
        {
            return new([], 0);
        }
        var page = await _state.ReadAsync(request.StartIndex, request.Count, false, ItemsProvider,
            ShowAllUserData, request.CancellationToken);
        request.CancellationToken.ThrowIfCancellationRequested();
        _rows = page.Items.ToArray();
        TotalCount = page.TotalItemCount;
        if (_currentPage > 0 && request.StartIndex >= TotalCount)
        {
            _ = InvokeAsync(RefreshDataAsync);
        }
        return page;
    }

    /// <summary>Disables native table selection during owner mutations or when the editor is read-only.</summary>
    /// <param name="item">The visible item whose checkbox is being rendered.</param>
    /// <param name="disabled">Whether the row can be changed.</param>
    /// <param name="check">False because CheckedItems supplies the authoritative checked state.</param>
    private void CheckboxDisabled(TItem item, out bool disabled, out bool check)
    {
        disabled = Disabled || _changing || _state == null;
        check = false;
    }

    /// <summary>Applies native checkbox changes only to the displayed rows and restores owner state after a failed callback.</summary>
    /// <param name="items">The table's complete checked set, including items outside the visible page.</param>
    /// <returns>The completion of relationship callbacks and checkbox synchronization.</returns>
    private async Task OnCheckedAsync(IEnumerable<TItem> items)
    {
        if (Disabled || _changing || _state == null)
        {
            return;
        }
        var keys = items.Select(ItemKey).ToHashSet();
        var removed = _rows.Where(item => _state.IsSelected(item) && !keys.Contains(ItemKey(item))).ToArray();
        var added = _rows.Where(item => !_state.IsSelected(item) && keys.Contains(ItemKey(item))).ToArray();
        _changing = true;
        try
        {
            if (removed.Length != 0)
            {
                await _state.ChangeAsync(removed, false, OwnerMutates, OnRemoved.HasDelegate ? values => OnRemoved.InvokeAsync(values) : null);
            }
            if (added.Length != 0)
            {
                await _state.ChangeAsync(added, true, OwnerMutates, OnAdded.HasDelegate ? values => OnAdded.InvokeAsync(values) : null);
            }
        }
        catch (Exception error)
        {
            if (OnError.HasDelegate)
            {
                await OnError.InvokeAsync(error);
            }
            else
            {
                Services.GetService<IGXNotificationService>()?.ReportError(error);
            }
        }
        finally
        {
            _changing = false;
            await InvokeAsync(StateHasChanged);
            await NotifyRelationshipChangedAsync();
        }
    }

    /// <summary>Notifies the owning form only after the authoritative selection identities have changed.</summary>
    /// <returns>The completion of the caller's selection-change notification.</returns>
    private async Task NotifyRelationshipChangedAsync()
    {
        var keys = SelectedItems().Select(ItemKey).ToHashSet();
        if (_observedKeys.SetEquals(keys))
        {
            return;
        }
        _observedKeys = keys;
        var context = EditContext ?? FormContext;
        if (context != null)
        {
            context.NotifyFieldChanged(RelationshipField ?? new FieldIdentifier(context.Model, string.Empty));
        }
        await SelectionChanged.InvokeAsync();
    }

    /// <summary>Resolves selector-specific labels through the existing localization infrastructure.</summary>
    /// <param name="key">The key in the library's Properties resource file.</param>
    /// <returns>The text in the current UI culture.</returns>
    private static string Text(string key) => Properties.Resources.ResourceManager.GetString(key, CultureInfo.CurrentUICulture)!;

    /// <inheritdoc />
    public void Dispose() => _state?.Dispose();
}

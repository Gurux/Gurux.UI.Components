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
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Logging;
using System.Diagnostics.CodeAnalysis;

namespace Gurux.UI.Components
{
    /// <summary>
    /// Renders a typed search input with selectable suggestions and keyboard navigation.
    /// </summary>
    /// <typeparam name="TValue">Type of the selected value and the available suggestions.</typeparam>
    public class GXDropdownSearch<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] TValue>
        : GXInputDropdown<TValue>
    {
        /// <summary>
        /// Gets or sets the requested immediate filtering mode.
        /// </summary>
        [Parameter]
        public bool Immediate { get; set; }

        /// <summary>
        /// Gets or sets the maximum number of unpaged suggestions shown; zero hides unpaged suggestions.
        /// </summary>
        [Parameter]
        public int MaxItems { get; set; } = 10;

        /// <summary>Gets or sets the server page size; zero preserves the existing unpaged suggestion behavior.</summary>
        [Parameter]
        public int PageSize { get; set; }

        /// <summary>Gets or sets whether paged requests include data belonging to all users.</summary>
        [Parameter]
        public bool ShowAllUserData { get; set; } = true;

        /// <summary>Gets the zero-based server page currently displayed.</summary>
        public int CurrentPage { get; private set; }

        /// <summary>Gets the total result count returned by the current paged search.</summary>
        public int TotalCount { get; private set; }

        /// <summary>Gets the number of pages in the current paged search.</summary>
        public int TotalPages => PageSize > 0 && TotalCount > 0 ? 1 + (TotalCount - 1) / PageSize : 0;

        /// <summary>Search text associated with the current page, used to restart changed queries at page zero.</summary>
        private string? _pageFilter;

        /// <summary>Gets the number of suggestions visible on the current page.</summary>
        private int VisibleItemLimit => PageSize > 0 && ItemsProvider != null ? PageSize : MaxItems;

        /// <summary>
        /// Gets or sets whether suggestions are shown when the search text is empty.
        /// </summary>
        [Parameter]
        public bool ShowItemsWhenEmpty { get; set; }

        /// <summary>
        /// Gets or sets the display label for a null selection without changing its bound value.
        /// </summary>
        [Parameter]
        public string? NullText { get; set; }

        /// <summary>Records whether typing has replaced the configured empty-value text.</summary>
        private bool _nullTextCleared;
        /// <summary>Requests that the browser clear the empty-value text on the next render.</summary>
        private bool _clearNullTextInput;
        /// <summary>Stores the result index currently highlighted by keyboard navigation.</summary>
        private int _highlightedIndex = -1;
        /// <summary>Records whether keyboard interaction has opened the result list.</summary>
        private bool _keyboardOpen;
        /// <summary>Records whether the user explicitly dismissed the current result list.</summary>
        private bool _dismissed;
        /// <summary>Records whether the search input currently owns browser focus.</summary>
        private bool _hasFocus;
        /// <summary>
        /// Opens the suggestion editing state when the search input receives focus.
        /// </summary>
        private void HandleFocus()
        {
            if (_hasFocus)
            {
                return;
            }
            _hasFocus = true;
            _dismissed = false;
            Filter ??= string.Empty;
        }
        /// <summary>
        /// Clears the suggestion list's focus, keyboard navigation, and temporary editing state.
        /// </summary>
        private void HandleBlur()
        {
            _hasFocus = false;
            _keyboardOpen = false;
            _highlightedIndex = -1;
            _editing = false;
            Filter = null;
        }
        /// <summary>Records whether a value edit is currently in progress.</summary>
        private bool _editing;
        /// <summary>Stores the value to restore when the current edit is canceled.</summary>
        private TValue? _editOriginal;
        /// <summary>
        /// Captures the original selection before keyboard editing starts.
        /// </summary>
        private void BeginEdit()
        {
            if (!_editing)
            {
                _editOriginal = Value;
                _editing = true;
            }
        }
        /// <summary>Stores the unique result-list identifier used by accessibility attributes.</summary>
        private readonly string _listId = "dropdown-" + Guid.NewGuid().ToString("N");

        /// <summary>
        /// Handles suggestion navigation, selection, dismissal, and restoration using keyboard shortcuts.
        /// </summary>
        /// <param name="e">Key event used to select suggestions or navigate server pages.</param>
        /// <returns>A task completing after the requested selection or page change.</returns>
        private async Task HandleKeyDown(KeyboardEventArgs e)
        {
            if (PageSize > 0 && e.Key is "PageDown" or "PageUp")
            {
                await SelectPageAsync(CurrentPage + (e.Key == "PageDown" ? 1 : -1));
                return;
            }
            if (e.Key is "ArrowDown" or "ArrowUp")
            {
                BeginEdit();
                _dismissed = false;
                _keyboardOpen = true;
                int count = Math.Min(_items.Count, VisibleItemLimit);
                if (count > 0)
                {
                    _highlightedIndex = _highlightedIndex < 0 ? (e.Key == "ArrowDown" ? 0 : count - 1) : Math.Clamp(_highlightedIndex + (e.Key == "ArrowDown" ? 1 : -1), 0, count - 1);
                }
                return;
            }
            if (e.Key == "Enter")
            {
                if (!_dismissed && _highlightedIndex >= 0 && _highlightedIndex < Math.Min(_items.Count, VisibleItemLimit))
                {
                    OnItemSelected(_items[_highlightedIndex]);
                }
                return;
            }
            if (e.Key == "Escape")
            {
                if (_editing && !EqualityComparer<TValue>.Default.Equals(Value, _editOriginal))
                {
                    CurrentValue = _editOriginal;
                    await OnSelected.InvokeAsync(_editOriginal);
                }
                _editing = false;
                _nullTextCleared = false;
                _clearNullTextInput = false;
                _cts?.Cancel();
                _dismissed = true;
                _keyboardOpen = false;
                _highlightedIndex = -1;
                Filter = null;
                return;
            }
            if (e.Key == "Backspace" && Value is null && !string.IsNullOrEmpty(NullText)
                && string.IsNullOrEmpty(Filter) && !_nullTextCleared)
            {
                _nullTextCleared = true;
                _clearNullTextInput = true;
                Filter = string.Empty;
                return;
            }
            _clearNullTextInput = false;
        }

        /// <summary>
        /// Gets or sets the injected logger used to report component activity and errors.
        /// </summary>
        [Inject]
        ILogger<GXDropdownSearch<TValue>>? Logger { get; set; }

        /// <summary>
        /// Resolves an unmatched string selection to a case-insensitive match in the supplied static items.
        /// </summary>
        protected override void OnParametersSet()
        {
            base.OnParametersSet();
            // Resolve supplied text to the actual item, including when Items loads later.
            // Prefer an exact match when the list contains names differing only by case.
            if (!_editing && ItemsProvider == null && Items != null && Value is string text &&
                !Items.Any(item => EqualityComparer<TValue>.Default.Equals(item, Value)))
            {
                foreach (var item in Items)
                {
                    if (item is string name && string.Equals(name, text, StringComparison.OrdinalIgnoreCase))
                    {
                        CurrentValue = item;
                        break;
                    }
                }
            }
        }


        /// <summary>
        /// Builds the component's HTML elements, attributes, and event handlers.
        /// </summary>
        /// <param name="builder">Renderer receiving the input, suggestions and optional page controls.</param>
        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            if (ItemsProvider == null && Items != null)
            {
                _items.Clear();
                if (!string.IsNullOrEmpty(Filter))
                {
                    _items.AddRange(Items.Where(s => FormatItem(s)?.Contains(Filter, StringComparison.OrdinalIgnoreCase) != false).Take(MaxItems));
                }
                else
                {
                    _items.AddRange(Items.Take(MaxItems));
                }
            }
            else
            {
                if (!_items.Any() && Items?.Any() == true)
                {
                    _items.AddRange(Items.Take(MaxItems));
                }
            }
            bool hasSelectedItem = (ItemsProvider == null ? Items ?? _items : _items)
                .Any(item => EqualityComparer<TValue>.Default.Equals(item, Value));
            if (_highlightedIndex >= Math.Min(_items.Count, VisibleItemLimit))
            {
                _highlightedIndex = -1;
            }
            bool showMenu = _hasFocus && !_dismissed && (_keyboardOpen || !string.IsNullOrEmpty(Filter) ||
                (!hasSelectedItem && ShowItemsWhenEmpty && (Filter != null || string.IsNullOrEmpty(Value?.ToString()))));
            var seq = 0;
            builder.OpenElement(seq++, "div");
            // Cancel native search-input clearing and form submission synchronously,
            // including when the Blazor event handler runs on the server.
            builder.AddAttribute(seq++, "onfocusin", "if(event.target.tagName === 'INPUT' && !event.target.dataset.dropdownKeys){event.target.dataset.dropdownKeys='true';event.target.addEventListener('keydown',function(e){if(!e.isComposing && ['ArrowDown','ArrowUp','Enter','Escape','PageDown','PageUp'].includes(e.key))e.preventDefault();});}");
            builder.OpenElement(seq++, "input");
            builder.AddAttribute(seq++, "placeholder", Properties.Resources.Search);
            builder.AddAttribute(seq++, "type", "search");
            builder.AddMultipleAttributes(seq++, AdditionalAttributes);
            builder.AddAttribute(seq++, "disabled", Disabled);
            builder.AddAttribute(seq++, "role", "combobox");
            builder.AddAttribute(seq++, "aria-expanded", showMenu && _items.Count > 0 ? "true" : "false");
            builder.AddAttribute(seq++, "aria-controls", _listId);
            builder.AddAttribute(seq++, "aria-autocomplete", "list");
            // Reserve the attribute sequence even when no option is highlighted.
            // Otherwise keyboard navigation shifts the input's element-reference frame.
            builder.AddAttribute(seq++, "aria-activedescendant", showMenu && _highlightedIndex >= 0
                ? $"{_listId}-{_highlightedIndex}" : null);
            if (!string.IsNullOrEmpty(NameAttributeValue))
            {
                builder.AddAttribute(seq++, "name", NameAttributeValue);
            }
            builder.AddAttribute(seq++, "class", GXComponentAttributes.CombineClasses("form-control", CssClass));

            if (string.IsNullOrEmpty(Filter))
            {
                if (Value is null && _nullTextCleared)
                {
                    builder.AddAttribute(seq++, "value", string.Empty);
                }
                else if (Value is null && NullText is not null)
                {
                    builder.AddAttribute(seq++, "value", NullText);
                }
                else
                {
                    builder.AddAttribute(seq++, "value", FormatItem(Value));
                }
            }
            else
            {
                builder.AddAttribute(seq++, "value", Filter);
            }

            builder.SetUpdatesAttributeName("value");

            // Clearing the search also clears the selected value and notifies its binding.
            builder.AddAttribute(seq++, "oninput", EventCallback.Factory.CreateBinder<string?>(this, async v =>
            {
                BeginEdit();
                Filter = _clearNullTextInput ? string.Empty : v ?? string.Empty;
                _highlightedIndex = -1;
                _keyboardOpen = false;
                _dismissed = false;
                _clearNullTextInput = false;
                if (Filter.Length == 0)
                {
                    _cts?.Cancel();
                    CurrentValue = default;
                    await OnSelected.InvokeAsync(Value);
                    if (ItemsProvider != null)
                    {
                        await RefreshDataAsync(false);
                        if (Filter == string.Empty)
                        {
                            Value = default;
                        }
                    }
                }
                else if (ItemsProvider != null)
                {
                    await RefreshDataAsync(true);
                    // A clear may have occurred while the provider was completing.
                    if (Filter == string.Empty)
                    {
                        Value = default;
                    }
                }
            }, Filter));
            builder.AddAttribute(seq++, "onkeydown", EventCallback.Factory.Create<KeyboardEventArgs>(this, HandleKeyDown));

            builder.AddAttribute(seq++, "onfocus", EventCallback.Factory.Create<FocusEventArgs>(this, _ => HandleFocus()));
            builder.AddAttribute(seq++, "onblur", EventCallback.Factory.Create<FocusEventArgs>(this, _ => HandleBlur()));

            // Capture the element reference for potential focus handling.
            builder.AddElementReferenceCapture(seq++, __inputRef => Element = __inputRef);

            builder.CloseElement();
            if (showMenu)
            {
                if (_items.Any())
                {
                    builder.OpenElement(seq++, "div");
                    builder.AddAttribute(seq++, "class", "dropdown-menu show");
                    builder.OpenElement(seq++, "div");
                    builder.AddAttribute(seq++, "id", _listId);
                    builder.AddAttribute(seq++, "role", "listbox");
                    int pos = 0;
                    foreach (var item in _items.Take(VisibleItemLimit))
                    {
                        builder.OpenElement(seq++, "a");
                        if (pos == _highlightedIndex || _highlightedIndex < 0 && item?.Equals(Value) == true)
                        {
                            builder.AddAttribute(seq++, "class", "dropdown-item active");
                        }
                        else
                        {
                            builder.AddAttribute(seq++, "class", "dropdown-item");
                        }
                        // Keep focus on the combobox until the click commits the option.
                        // Keyboard selection uses Arrow keys and Enter through aria-activedescendant.
                        builder.AddAttribute(seq++, "tabindex", "-1");
                        builder.AddEventPreventDefaultAttribute(seq++, "onpointerdown", true);
                        builder.AddAttribute(seq++, "id", $"{_listId}-{pos}");
                        builder.AddAttribute(seq++, "role", "option");
                        builder.AddAttribute(seq++, "aria-selected", pos == _highlightedIndex ? "true" : "false");
                        builder.AddAttribute(seq++, "value", pos.ToString());
                        builder.AddAttribute(seq++, "onclick", EventCallback.Factory.Create<MouseEventArgs?>(this, v => OnItemSelected(item)));
                        if (Template != null)
                        {
                            builder.AddContent(seq++, Template(item));
                        }
                        else
                        {
                            builder.AddContent(seq++, item is null && NullText is not null ? NullText : FormatItem(item));
                        }
                        builder.CloseElement(); // </dropdown-item>
                        ++pos;
                    }
                    builder.CloseElement(); // </listbox>
                    if (ItemsProvider != null && PageSize > 0 && TotalPages > 1)
                    {
                        builder.OpenElement(seq++, "div");
                        builder.AddAttribute(seq++, "class", "dropdown-search-pagination d-flex justify-content-between");
                        builder.OpenRegion(seq++);
                        RenderPageButton(builder, "dropdown-search-previous", "PreviousPage", "\u2039", CurrentPage - 1, CurrentPage == 0);
                        builder.CloseRegion();
                        builder.OpenRegion(seq++);
                        RenderPageButton(builder, "dropdown-search-next", "NextPage", "\u203a", CurrentPage + 1, CurrentPage >= TotalPages - 1);
                        builder.CloseRegion();
                        builder.CloseElement();
                    }
                    builder.CloseElement(); // </dropdown-menu>
                }
            }
            builder.CloseElement(); // </dropdown>         
        }

        /// <summary>Renders an accessible page control that keeps the search input focused when clicked.</summary>
        /// <param name="builder">Renderer receiving the page control.</param>
        /// <param name="cssClass">CSS class identifying the page direction.</param>
        /// <param name="resourceKey">Localized accessible name of the page control.</param>
        /// <param name="symbol">Directional symbol displayed on the control.</param>
        /// <param name="page">Zero-based page requested by the control.</param>
        /// <param name="disabled">Whether the requested direction has no available page.</param>
        private void RenderPageButton(RenderTreeBuilder builder, string cssClass, string resourceKey, string symbol, int page, bool disabled)
        {
            builder.OpenElement(0, "button");
            builder.AddAttribute(1, "type", "button");
            builder.AddAttribute(2, "class", "btn btn-link " + cssClass);
            builder.AddAttribute(3, "aria-label", Properties.Resources.ResourceManager.GetString(resourceKey));
            builder.AddAttribute(4, "disabled", disabled);
            builder.AddEventPreventDefaultAttribute(5, "onpointerdown", true);
            builder.AddAttribute(6, "onclick", EventCallback.Factory.Create<MouseEventArgs>(this, () => SelectPageAsync(page)));
            builder.AddContent(7, symbol);
            builder.CloseElement();
        }

        /// <summary>Loads a server page without replacing the selected value.</summary>
        /// <param name="page">Zero-based page index, clamped to the available range.</param>
        /// <returns>A task completing when the selected page has been loaded.</returns>
        public async Task SelectPageAsync(int page)
        {
            if (PageSize <= 0 || ItemsProvider == null)
            {
                return;
            }
            CurrentPage = Math.Clamp(page, 0, Math.Max(0, TotalPages - 1));
            _highlightedIndex = -1;
            _keyboardOpen = true;
            _dismissed = false;
            await RefreshDataAsync();
        }

        /// <summary>Loads a page of matching suggestions, or preserves the base loader when paging is disabled.</summary>
        /// <param name="renderOnSuccess">Whether accepted results request a component render.</param>
        /// <returns>A task completing after the latest non-cancelled search has been applied.</returns>
        public override async Task RefreshDataAsync(bool renderOnSuccess = true)
        {
            if (PageSize <= 0 || ItemsProvider == null)
            {
                await base.RefreshDataAsync(renderOnSuccess);
                return;
            }
            if (!string.Equals(_pageFilter ?? string.Empty, Filter ?? string.Empty, StringComparison.Ordinal))
            {
                CurrentPage = 0;
                _pageFilter = Filter;
            }
            _cts?.Cancel();
            _cts?.Dispose();
            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            var request = new GXItemsProviderRequest(CurrentPage * PageSize, PageSize, ShowAllUserData, false, null, false, Filter, token);
            try
            {
                var result = await ItemsProvider(request);
                if (token.IsCancellationRequested)
                {
                    return;
                }
                _items.Clear();
                _items.AddRange(result.Items);
                TotalCount = Math.Max(0, result.TotalItemCount);
                if (renderOnSuccess)
                {
                    StateHasChanged();
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
        }

        /// <summary>
        /// Applies the clicked suggestion and clears keyboard and editing state.
        /// </summary>
        private void OnItemSelected(TValue? e)
        {
            _editing = false;
            _highlightedIndex = -1;
            _keyboardOpen = false;
            _dismissed = true;
            _nullTextCleared = false;
            CurrentValue = e;
            OnSelected.InvokeAsync(e);
            Filter = null;
        }

        /// <summary>
        /// Loads initial suggestions when an item provider exists and initializes the base dropdown.
        /// </summary>
        protected override async Task OnInitializedAsync()
        {
            await base.OnInitializedAsync();
        }

        /// <inheritdoc />
        protected override async Task OnAfterRenderAsync(bool firstRender)
        {
            await base.OnAfterRenderAsync(firstRender);
        }

        /// <inheritdoc />
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _cts?.Cancel();
                _cts?.Dispose();
                _cts = null;
            }
            base.Dispose(disposing);
        }
    }
}

# Gurux.UI.Components

Reusable Razor UI components for Gurux web, Windows, iOS, and Android applications. The library provides common form controls, layouts, navigation, tables, dialogs, notifications, file handling, and Markdown rendering for .NET applications built with Blazor.

## Requirements

- .NET 10.0 or later
- A Blazor application (WebAssembly, Server, or Web App)

## Install

Add the package to your application when it is available from your configured NuGet feed:

```bash
dotnet add package Gurux.UI.Components
```

Alternatively, reference the project directly from a solution:

```xml
<ProjectReference Include="..\\Gurux.UI.Components\\Gurux.UI.Components.csproj" />
```

Register the local-storage service in `Program.cs`:

```csharp
using Gurux.UI.Components;

builder.Services.AddScoped<IGXLocalStorage, GXLocalStorage>();
```

Add the component namespace to `_Imports.razor`:

```razor
@using Gurux.UI.Components
```

## Included components

- **Inputs:** text, number, email, password, phone, IP address, file, checkbox, switch, search, dropdown, date/time, and color controls.
- **Layout and navigation:** accordion, tabs, panels, menus, context menus, tooltips, callouts, badges, and spinners.
- **Data and feedback:** tables, progress bars, dialogs, validation UI, notifications, and Markdown rendering.
- **Browser integration:** local and cookie storage, resource storage, auto-refresh, image handling, and file selection.

## Component documentation

Usage examples are included in each component's XML documentation and generated API
reference. Razor components keep their class documentation in the adjacent `.razor.cs`
partial class. Code-built components document their class in the existing `.cs` file.

| Component | Examples and integration notes |
|---|---|
| [GXSidePanel](Development/Panel/GXSidePanel.razor.cs) | Arbitrary content and panel lifetime |
| [GXHelpContentView](Development/Help/GXHelpContentView.razor.cs) | Provider content and empty states |
| [GXHelpPanel](Development/Help/GXHelpPanel.razor.cs) | Contextual help in an application layout |
| [GXHelpContext](Development/Help/GXHelpContext.razor.cs) | Help providers, registration and topic selection |
| [GXInputText](Development/GXInputText.razor.cs) | Text binding and HTML attributes |
| [GXInputNumber](Development/GXInputNumber.cs) | Numeric bounds and form integration |
| [GXMarkdownView](Development/GXMarkdownView.razor.cs) | Inline Markdown |
| [GXFeedViewer](Development/GXFeedViewer.razor.cs) | RSS/Atom feeds and same-origin proxies |
| [GXMap](Development/GXMap.razor.cs) | Markers and proxied map tiles |
| [GXItemSelector](Development/Selection/GXItemSelector.razor.cs) | Paged selection, provider restrictions, form integration and owner callbacks |
| [GXTable](Development/Table/GXTable.razor.cs) | Column customization, persistence and row links |
| [GXMenuBar](Development/GXMenuBar.razor.cs) | Locations, menu IDs, dropdown commands and navigation guards |
| [GXMenuControl](Development/GXMenuControl.razor.cs) | Declarative dropdowns and policy checks |
| [GXTabControl](Development/Tab/GXTabControl.razor.cs) | Persistent tab selection |
| [GXTextDiff](Development/TestDiff/GXTextDiff.razor.cs) | Text and hexadecimal byte comparison, offsets, binding and optional saved input |
| [GXTemplateTokenEditor](Development/TemplateToken/GXTemplateTokenEditor.razor.cs) | Token editing, validation and previews |
| [GXTemplateTokenText](Development/TemplateToken/GXTemplateTokenText.razor.cs) | URL presentation tags |
| [GXBitEditor](Development/BitEditor/GXBitEditor.razor.cs) | Bit editing, representations and virtualization |

The separately maintained data-view sources have documentation alongside
[GXViewEditor](Views/GXViewEditor.razor.cs) and [GXViewTable](Views/GXViewTable.razor.cs).
These sources are outside the current `Development` library project.

## Selecting records

Import `Gurux.UI.Components.Selection` and use `GXItemSelector<TItem>` to display a paged list with checkboxes. Keep selected records in an owner-provided collection and supply a stable, unique `ItemKey`. The standard local-storage registration shown above is required by the table's page-size dropdown. No AMI types, endpoints, roles or services are required.

~~~razor
@using Gurux.UI.Components.Selection
@using Microsoft.AspNetCore.Components.Web.Virtualization

<GXItemSelector TItem="int" SelectedItems="@(() => _selected)"
                ItemKey="@(item => item)" ItemsProvider="ReadItemsAsync">
    <ItemContent>@context</ItemContent>
</GXItemSelector>

@code {
    private readonly List<int> _selected = [];

    private static ValueTask<ItemsProviderResult<int>> ReadItemsAsync(GXRelationshipQuery<int> query)
    {
        query.CancellationToken.ThrowIfCancellationRequested();
        IEnumerable<int> matching = Enumerable.Range(1, 100);
        if (query.Included != null)
        {
            matching = matching.Where(query.Included.Contains);
        }
        matching = matching.Where(item => !query.Excluded.Contains(item));
        int count = matching.Count();
        return ValueTask.FromResult(new ItemsProviderResult<int>(
            matching.Skip(query.StartIndex).Take(query.Count).ToArray(), count));
    }
}
~~~

Apply search filters, access checks and the `Included` / `Excluded` identity restrictions **before paging**. Return the matching total, not just the current page length. Initially selected records are displayed first; their opening snapshot keeps row positions stable while selections change. The header checkbox affects only visible rows, retaining hidden selections. Pass `query.CancellationToken` to asynchronous data access.

The component initializes automatically. For asynchronously loaded defaults, set `AutoInitialize="false"` and call `InitializeAsync()` after loading them. Call `RefreshDataAsync()` after changing filter criteria or the collection externally. Call `InitializeAsync()` again when switching to another edit model to capture its new opening snapshot.

Use `HeaderContent`, `ItemContent`, `FilterContent` and `ButtonContent` to customize display. Put application labels in localized resources. `PageSize` supports two-way binding. `SelectionChanged` reports actual identity changes; `OnError` reports rejected mutations, falling back to the optional `IGXNotificationService`. With `OwnerMutates="true"`, supply `OnAdded` and `OnRemoved` to perform changes yourself; failed callbacks restore the original in-memory collection. The component cannot undo external server side effects.

Supply `EditContext` and `RelationshipField` to mark the appropriate form field modified, or use the cascading edit context. Viewing, filtering and paging do not mark the form modified. `ShowAllUserData` merely passes the caller's requested scope to the provider; the application must authorize the control and the endpoint must enforce access.

The AMI client retains `GXRelationshipSelector<TItem>` as an adapter for its administrator controls and shared edit contexts. Script-method request/page DTOs remain in AMI. Local AMI builds prefer the sibling UI checkout; `GuruxUIComponentsProject` can override its path. Builds without that checkout require the new `Gurux.UI.Components` 4.0.2612.901 package to be published first. No package is published by this change.

Run the independent selector suite with `dotnet test Tests/Selection/Selection.Tests.csproj` for .NET 10 and 11.

## License

This software is available under either of the following licenses:

- **Open-source license:** GNU General Public License, version 2 only
  (GPL-2.0-only). See [LICENSE](LICENSE) for the full license text.
- **Commercial license:** Available from Gurux Ltd under a separate
  written agreement. This option allows use under the terms of that
  agreement instead of GPL-2.0-only.

A valid commercial license is required to use the commercial licensing
option. See [Gurux Commercial License Notice](LICENSES/LicenseRef-Gurux-Commercial.txt).

For commercial licensing inquiries, [contact Gurux Ltd](https://www.gurux.fi/).

## Links

- [Gurux](https://www.gurux.fi/)
- [Project repository](https://github.com/gurux/gurux.ui.components)


## Notification page lifetime

GXNotificationService automatically observes successful LocationChanged events
when NavigationManager is available through dependency injection. Page-scoped
notifications (the default) are removed when leaving their page; Global notices
remain. Rejected navigation has no effect. Each notice tracks the page where it
was added so a destination notice is not erased by late navigation callbacks.

The default tab classifier retains notices for same-path URL changes affecting
only tab/tab2 query parameters. An optional ITabRouteResolver.IsTabNavigation
implementation can recognize application-specific canonical tab routes. The
service detaches navigation tracking on disposal. Manually constructed services
without a NavigationManager do not track browser navigation.

## Adaptive appearance

Opt-in layout, Bootstrap/Bootswatch theme and color-mode management is documented
in [GXThemeProvider](Development/GXThemeProvider.razor) and [GXAdaptiveLayout](Development/GXAdaptiveLayout.razor). `Default` preserves
the existing layout; select `Auto` explicitly to enable client-platform styling.

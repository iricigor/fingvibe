using FingVibe.Core.Storage;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace FingVibe.App;

/// <summary>One row of the SQL schema sidebar: a topic group, a view or table, its description, or a column.</summary>
public sealed class SqlSchemaNode
{
    private static readonly FontFamily CodeFont = new("Consolas");
    private static readonly FontFamily TextFont = new("Segoe UI");

    public string Label { get; init; } = string.Empty;
    public string? Detail { get; init; }
    public string? JoinText { get; init; }
    public bool IsKey { get; init; }
    public bool IsGroup { get; init; }
    public bool IsCode { get; init; }
    /// <summary>Text inserted into the query when the row is invoked; null rows are not insertable.</summary>
    public string? Insert { get; init; }
    public string AutomationId { get; init; } = string.Empty;
    public string AccessibleName { get; init; } = string.Empty;
    public string? ToolTip { get; init; }
    public bool IsExpanded { get; set; }
    public List<SqlSchemaNode> Children { get; init; } = [];

    public FontFamily LabelFont => IsCode ? CodeFont : TextFont;
    public Windows.UI.Text.FontWeight LabelWeight => IsGroup ? FontWeights.SemiBold : FontWeights.Normal;
    public Visibility KeyVisibility => IsKey ? Visibility.Visible : Visibility.Collapsed;
    public Visibility JoinVisibility => string.IsNullOrEmpty(JoinText) ? Visibility.Collapsed : Visibility.Visible;
    public Visibility DetailVisibility => string.IsNullOrEmpty(Detail) ? Visibility.Collapsed : Visibility.Visible;
}

public sealed partial class SqlEditorPage
{
    private const string StorageGroup = "Storage tables (advanced)";

    internal static IReadOnlyList<SqlSchemaNode> BuildSchemaNodes(string? filter)
    {
        var query = filter?.Trim() ?? string.Empty;
        bool Matches(string value) => value.Contains(query, StringComparison.OrdinalIgnoreCase);
        var nodes = new List<SqlSchemaNode>();

        foreach (var group in InventoryReportingSchema.ViewGroups)
        {
            var views = new List<SqlSchemaNode>();
            foreach (var view in InventoryReportingSchema.Views.Where(view => view.Group == group))
            {
                var columns = view.ColumnDetails;
                var viewMatch = query.Length == 0 || Matches(view.Name) || Matches(view.Title);
                var columnMatch = query.Length > 0 && columns.Any(column => Matches(column.Name));
                if (!viewMatch && !columnMatch) continue;
                views.Add(ObjectNode(view.Name, view.Title, view.Description, columnMatch,
                    columns.Select(column => ColumnNode(view.Name, column.Name, column.IsKey, column.JoinsTo))));
            }
            if (views.Count > 0) nodes.Add(GroupNode(group, views, expanded: true));
        }

        var tables = new List<SqlSchemaNode>();
        foreach (var table in InventoryReportingSchema.Tables)
        {
            var columns = table.Columns.Split(", ");
            var tableMatch = query.Length == 0 || Matches(table.Name);
            var columnMatch = query.Length > 0 && columns.Any(Matches);
            if (!tableMatch && !columnMatch) continue;
            tables.Add(ObjectNode(table.Name, null, table.Description, columnMatch,
                columns.Select(column => ColumnNode(table.Name, column, false, null))));
        }
        // Internal storage stays collapsed unless the filter found something there.
        if (tables.Count > 0) nodes.Add(GroupNode(StorageGroup, tables, expanded: query.Length > 0));
        return nodes;
    }

    private static SqlSchemaNode GroupNode(string name, List<SqlSchemaNode> children, bool expanded) => new()
    {
        Label = name,
        Detail = children.Count.ToString(System.Globalization.CultureInfo.CurrentCulture),
        IsGroup = true,
        IsExpanded = expanded,
        AutomationId = $"SqlSchema-group-{Slug(name)}",
        AccessibleName = $"{name}, {children.Count} {(children.Count == 1 ? "item" : "items")}",
        Children = children
    };

    private static SqlSchemaNode ObjectNode(string name, string? title, string description, bool expanded,
        IEnumerable<SqlSchemaNode> columns)
    {
        var children = new List<SqlSchemaNode>
        {
            new()
            {
                Detail = description,
                AutomationId = $"SqlSchema-note-{name}",
                AccessibleName = description
            }
        };
        children.AddRange(columns);
        return new()
        {
            Label = name,
            Detail = title,
            IsCode = true,
            Insert = name,
            IsExpanded = expanded,
            AutomationId = $"SqlSchema-object-{name}",
            AccessibleName = title is null ? $"{name}, storage table" : $"{name}, {title}",
            ToolTip = description,
            Children = children
        };
    }

    private static SqlSchemaNode ColumnNode(string owner, string name, bool isKey, string? joinsTo) => new()
    {
        Label = name,
        IsCode = true,
        IsKey = isKey,
        JoinText = joinsTo is null ? null : $"\u2192 {joinsTo}",
        Insert = name,
        AutomationId = $"SqlSchema-column-{owner}-{name}",
        AccessibleName = name + (isKey ? ", key column" : string.Empty)
            + (joinsTo is null ? string.Empty : $", joins {joinsTo}.{name}")
    };

    private static string Slug(string value) =>
        new string(value.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    private void RefreshSchemaTree()
    {
        var nodes = BuildSchemaNodes(SchemaFilter.Text);
        SchemaTree.ItemsSource = nodes;
        SchemaEmptyText.Visibility = nodes.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SchemaFilter_TextChanged(object sender, TextChangedEventArgs e) => RefreshSchemaTree();

    private void SchemaTree_ItemInvoked(TreeView sender, TreeViewItemInvokedEventArgs args)
    {
        if (args.InvokedItem is not SqlSchemaNode node) return;
        if (node.Insert is { } text)
        {
            InsertIntoQuery(text);
        }
        else if (node.IsGroup && sender.ContainerFromItem(node) is TreeViewItem container)
        {
            container.IsExpanded = !container.IsExpanded;
        }
    }

    // Inserts at the editor caret (replacing any selection) without moving keyboard focus out of the schema tree.
    private void InsertIntoQuery(string text)
    {
        var current = SqlText.Text;
        var start = Math.Min(SqlText.SelectionStart, current.Length);
        var length = Math.Min(SqlText.SelectionLength, current.Length - start);
        SqlText.Text = current.Remove(start, length).Insert(start, text);
        SqlText.SelectionStart = start + text.Length;
    }

    private void SqlSidebarTabs_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        var schema = sender.SelectedItem == SqlSchemaTab;
        SchemaPanel.Visibility = schema ? Visibility.Visible : Visibility.Collapsed;
        ExamplesPanel.Visibility = schema ? Visibility.Collapsed : Visibility.Visible;
    }

    private void SqlLayout_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        // Narrow windows stack the sidebar below the query and results instead of squeezing the editor.
        var stacked = e.NewSize.Width < 900;
        SqlSidebarColumn.Width = stacked ? new GridLength(0) : new GridLength(380);
        SqlLayout.ColumnSpacing = stacked ? 0 : 24;
        Grid.SetRow(SqlSidebar, stacked ? 1 : 0);
        Grid.SetColumn(SqlSidebar, stacked ? 0 : 1);
        SqlSidebar.BorderThickness = stacked ? new Thickness(0, 1, 0, 0) : new Thickness(1, 0, 0, 0);
        SqlSidebar.Padding = stacked ? new Thickness(0, 16, 0, 0) : new Thickness(24, 0, 0, 0);
    }
}

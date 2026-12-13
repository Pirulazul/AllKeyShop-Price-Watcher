using static AllKeyShopPriceWatcher.Labels;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace AllKeyShopPriceWatcher
{
    internal sealed class SettingsView : UserControl
    {
        private readonly Func<Preferences> preferences;
        private readonly DataGrid lists;
        private readonly TextBox interval;

        internal SettingsView(Func<Preferences> preferences, PluginUpdates updates = null)
        {
            this.preferences = preferences;
            var layout = new StackPanel { Margin = new Thickness(12) };
            Content = new ScrollViewer { Content = layout, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

            var updateRow = new WrapPanel();
            var find = new Button { Content = T("Check"), Padding = new Thickness(8, 4, 8, 4),
                IsEnabled = updates != null };
            var mode = new ComboBox { ItemsSource = new[] { T("Off"), T("Detect"), T("Install") },
                MinWidth = 210, VerticalAlignment = VerticalAlignment.Center };
            mode.SetBinding(ComboBox.SelectedIndexProperty, Edit(nameof(Preferences.UpdateMode)));
            updateRow.Children.Add(find);
            updateRow.Children.Add(new Label { Content = T("Action"), Target = mode, Margin = new Thickness(8, 0, 0, 0) });
            updateRow.Children.Add(mode);
            layout.Children.Add(updateRow);
            var installed = Format("Installed", PluginUpdates.Installed.ToString(3));
            var updateStatus = new TextBlock { Text = installed, Margin = new Thickness(0, 4, 0, 12), TextWrapping = TextWrapping.Wrap };
            layout.Children.Add(updateStatus);
            find.Click += async (_, __) =>
            {
                find.IsEnabled = false;
                updateStatus.Text = installed + " · " + T("Checking");
                try { updateStatus.Text = installed + " · " + await updates.Search(true); }
                finally { find.IsEnabled = true; }
            };

            layout.Children.Add(Check(T("Startup"), nameof(Preferences.Startup)));
            layout.Children.Add(Check(T("Notify"), nameof(Preferences.Notify)));

            layout.Children.Add(Check(T("Periodic"), nameof(Preferences.UseGeneralInterval)));
            layout.Children.Add(new TextBlock { Text = T("Interval") });
            interval = new TextBox { Width = 90, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 3, 0, 12) };
            interval.SetBinding(TextBox.TextProperty, Edit(nameof(Preferences.Interval)));
            interval.SetBinding(IsEnabledProperty, nameof(Preferences.UseGeneralInterval));
            layout.Children.Add(interval);

            var actions = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            layout.Children.Add(actions);
            actions.Children.Add(Button(T("Add"), () =>
            {
                var list = new WatchList();
                this.preferences().Lists.Add(list);
                lists.SelectedItem = list;
                lists.ScrollIntoView(list);
            }));
            actions.Children.Add(Button(T("Remove"), () =>
            {
                if (lists.SelectedItem is WatchList list) this.preferences().Lists.Remove(list);
            }));
            actions.Children.Add(Button(T("Up"), () => Move(-1)));
            actions.Children.Add(Button(T("Down"), () => Move(1)));

            lists = new DataGrid
            {
                AutoGenerateColumns = false,
                CanUserAddRows = false,
                CanUserDeleteRows = false,
                CanUserSortColumns = false,
                MaxHeight = 340,
                SelectionMode = DataGridSelectionMode.Single,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            lists.Columns.Add(Column(T("Name"), nameof(WatchList.Name), 130, true));
            lists.Columns.Add(Column(T("Url"), nameof(WatchList.Url), 260, true));
            lists.Columns.Add(Toggle(T("Active"), nameof(WatchList.Enabled)));
            lists.Columns.Add(Toggle(T("Ignore"), nameof(WatchList.IgnoreOwned)));
            lists.Columns.Add(Toggle(T("Alerts"), nameof(WatchList.Notify)));
            lists.Columns.Add(Column(T("Margin"), nameof(WatchList.Margin), 80, true));
            lists.Columns.Add(Column(T("Absolute"), nameof(WatchList.AbsoluteMargin), 80, true));
            lists.Columns.Add(Column(T("Minutes"), nameof(WatchList.Interval), 75, true));
            lists.Columns.Add(new DataGridComboBoxColumn
            {
                Header = T("Sellers"),
                ItemsSource = SellerOption.Options,
                DisplayMemberPath = nameof(SellerOption.Label),
                SelectedValuePath = nameof(SellerOption.Value),
                SelectedValueBinding = Edit(nameof(WatchList.Sellers)),
                Width = 175
            });
            lists.IsSynchronizedWithCurrentItem = false;
            layout.Children.Add(lists);
            var filters = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            filters.DataContext = null;
            filters.Children.Add(Choice(T("Compare"), nameof(WatchList.AnnualLow),
                new[] { new { Label = T("Low"), Value = false }, new { Label = T("Annual"), Value = true } }));
            filters.Children.Add(Choice(T("Platform"), nameof(WatchList.Platform), new[] {
                "Todas", "Steam", "GOG", "Epic Games", "Windows", "Xbox/PC", "Xbox", "Ubisoft Connect", "Editor" }));
            filters.Children.Add(Choice(T("Region"), nameof(WatchList.Region), new[] {
                "Todas", "Global + Europa", "Global", "Europa", "España", "ROW" }));
            filters.Children.Add(Choice(T("Edition"), nameof(WatchList.Edition), new[] {
                "Todas", "Standard", "Deluxe", "Ultimate", "Early Access", "Uncut", "Bundle" }, true));
            filters.Children.Add(Check(T("Gifts"), nameof(WatchList.IncludeGifts)));
            layout.Children.Add(new TextBlock { Text = T("Filters"), FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 12, 0, 0) });
            layout.Children.Add(filters);
            lists.SelectionChanged += (_, __) =>
            {
                filters.DataContext = lists.SelectedItem;
                filters.IsEnabled = lists.SelectedItem != null;
            };
            filters.IsEnabled = false;
            layout.Children.Add(new TextBlock
            {
                Text = T("EditHint") + " " + T("PriceHint"),
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0)
            });
            var columnPanel = new StackPanel();
            var section = new Expander { Content = columnPanel, IsExpanded = false,
                Header = T("Columns"), Margin = new Thickness(0, 16, 0, 6) };
            layout.Children.Add(section);
            layout.Children.Add(new Expander
            {
                Header = T("Advanced"), Content = networkPanel, IsExpanded = false,
                Margin = new Thickness(0, 6, 0, 8)
            });
            networkPanel.Children.Add(new TextBlock { Text = T("NetworkHint"), TextWrapping = TextWrapping.Wrap });
            AddNumber(nameof(NetworkOptions.GamesPerHour));
            AddNumber(nameof(NetworkOptions.RequestDelaySeconds));
            AddNumber(nameof(NetworkOptions.TimeoutSeconds));
            AddNumber(nameof(NetworkOptions.ListCacheMinutes));
            AddNumber(nameof(NetworkOptions.HistoryHours));
            AddNumber(nameof(NetworkOptions.PauseMinutes));
            AddNumber(nameof(NetworkOptions.MaxPauseMinutes));
            networkPanel.Children.Add(Check(T("PrioritizeDrops"), nameof(NetworkOptions.PrioritizeDrops)));
            networkPanel.Children.Add(Check(T("ProgressivePause"), nameof(NetworkOptions.ProgressivePause)));
            networkPanel.Children.Add(Button(T("ResetNetwork"), () =>
            {
                networkPanel.DataContext = this.preferences().Network = new NetworkOptions();
            }));
            var columns = new DataGrid
            {
                AutoGenerateColumns = false, CanUserAddRows = false, CanUserDeleteRows = false,
                CanUserSortColumns = false, CanUserReorderColumns = false, MaxHeight = 290,
                SelectionMode = DataGridSelectionMode.Single
            };
            columns.Columns.Add(Toggle(T("Show"), nameof(ColumnPreference.Visible)));
            columns.Columns.Add(Column(T("Column"), nameof(ColumnPreference.Label), 180));
            columns.SetBinding(ItemsControl.ItemsSourceProperty, nameof(Preferences.Columns));
            var columnActions = new WrapPanel();
            columnActions.Children.Add(Button(T("ColumnUp"), () => MoveColumn(columns, -1)));
            columnActions.Children.Add(Button(T("ColumnDown"), () => MoveColumn(columns, 1)));
            columnPanel.Children.Add(columnActions);
            columnPanel.Children.Add(columns);
            columnGrid = columns;
            Loaded += (_, __) => Bind();
        }

        private readonly DataGrid columnGrid;
        private readonly StackPanel networkPanel = new StackPanel();
        private readonly List<TextBox> networkInputs = new List<TextBox>();

        private void AddNumber(string property)
        {
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            var input = new TextBox { Width = 80, Margin = new Thickness(0, 0, 10, 0) };
            input.SetBinding(TextBox.TextProperty, Edit(property));
            networkInputs.Add(input);
            row.Children.Add(input);
            row.Children.Add(new TextBlock
            {
                Text = T(property), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center
            });
            networkPanel.Children.Add(row);
        }

        internal void Bind()
        {
            DataContext = preferences();
            networkPanel.DataContext = ((Preferences)DataContext).Network;
            lists.ItemsSource = ((Preferences)DataContext).Lists;
            if (lists.SelectedIndex < 0 && lists.Items.Count > 0) lists.SelectedIndex = 0;
        }

        private static FrameworkElement Choice(string caption, string property, System.Collections.IEnumerable values,
            bool editable = false)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 0, 12, 8) };
            panel.Children.Add(new TextBlock { Text = caption });
            var box = new ComboBox { MinWidth = 145, IsEditable = editable };
            var binding = Edit(property);
            if (editable)
            {
                var editions = (string[])values;
                box.ItemsSource = editions.Select(FilterLabel).ToArray();
                binding.Converter = new EditionConverter(editions);
                box.SetBinding(ComboBox.TextProperty, binding);
            }
            else
            {
                box.ItemsSource = values is string[] options
                    ? options.Select(value => new { Value = value, Label = FilterLabel(value) }).ToArray()
                    : values;
                box.DisplayMemberPath = "Label";
                box.SelectedValuePath = "Value";
                box.SetBinding(ComboBox.SelectedValueProperty, binding);
            }
            panel.Children.Add(box);
            return panel;
        }

        internal bool Commit() => lists.CommitEdit(DataGridEditingUnit.Cell, true) &&
            lists.CommitEdit(DataGridEditingUnit.Row, true) &&
            columnGrid.CommitEdit(DataGridEditingUnit.Cell, true) &&
            columnGrid.CommitEdit(DataGridEditingUnit.Row, true) && !Validation.GetHasError(interval) &&
            !networkInputs.Any(Validation.GetHasError);

        private void MoveColumn(DataGrid grid, int delta)
        {
            var items = preferences().Columns;
            var selected = grid.SelectedItem as ColumnPreference;
            var index = items.IndexOf(selected);
            if (index >= 0 && index + delta >= 0 && index + delta < items.Count)
            {
                items.Move(index, index + delta);
                grid.SelectedItem = selected;
                grid.ScrollIntoView(selected);
            }
        }

        private void Move(int delta)
        {
            var collection = preferences().Lists;
            var index = collection.IndexOf(lists.SelectedItem as WatchList);
            if (index >= 0 && index + delta >= 0 && index + delta < collection.Count)
                collection.Move(index, index + delta);
        }

        private static CheckBox Check(string label, string property)
        {
            var check = new CheckBox { Content = label, Margin = new Thickness(0, 0, 0, 8) };
            check.SetBinding(CheckBox.IsCheckedProperty, Edit(property));
            return check;
        }

        private static Binding Edit(string path) => new Binding(path)
        {
            Mode = BindingMode.TwoWay,
            UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged,
            ValidatesOnExceptions = true,
            ConverterCulture = CultureInfo.CurrentCulture
        };

        private static DataGridCheckBoxColumn Toggle(string label, string path) =>
            new DataGridCheckBoxColumn { Header = label, Binding = Edit(path) };

        internal static DataGridTextColumn Column(string label, string path, int width, bool edit = false) =>
            new DataGridTextColumn
            {
                Header = label, Binding = edit ? Edit(path) : new Binding(path),
                Width = Math.Max(width, label.Length * 8 + 30), IsReadOnly = !edit
            };

        internal static Button Button(string label, Action click)
        {
            var button = new Button { Content = label, Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 8, 4) };
            button.Click += (_, __) => click();
            return button;
        }

        public sealed class SellerOption
        {
            public SellerScope Value { get; set; }
            public string Label { get; set; }
            public static SellerOption[] Options => new[]
            {
                new SellerOption { Value = SellerScope.All, Label = T("AllSellers") },
                new SellerOption { Value = SellerScope.Official, Label = T("Official") },
                new SellerOption { Value = SellerScope.Resellers, Label = T("Resellers") }
            };
        }
    }

    internal sealed class WatchRow
    {
        internal WatchRow(WatchList list, ListSnapshot snapshot, WishlistGame game, GamePrices prices,
            HashSet<string> owned, int interval, bool stale, int historyHours = 72)
        {
            ListId = list.Id;
            ListName = list.Name;
            Name = game.Name;
            Url = game.Url;
            Owned = owned.Contains(OfferRules.TitleKey(game.Name));
            Excluded = list.IgnoreOwned && Owned;
            var current = prices?.Current(list);
            var history = prices?.Low(list, false);
            var annual = prices?.Low(list, true);
            var low = list.AnnualLow ? annual : history;
            AnnualAmount = annual?.Amount;
            Variant = current?.Description ?? "—";
            Reference = list.AnnualLow ? T("Annual") : T("Low");
            ReferenceDetails = Reference + " · " + (low?.Description ?? T("NoPoints")) +
                " · " + (low?.Merchant ?? "—") + " · " + (low?.Date.ToLocalTime().ToString("g") ?? "—");
            OfficialAmount = prices?.Current(list, true)?.Amount;
            CurrentAmount = current?.Amount;
            LowAmount = history?.Amount;
            Difference = low?.Amount > 0 ? (CurrentAmount - low.Amount) / low.Amount : null;
            SavingsRate = OfficialAmount > 0 ? (OfficialAmount - CurrentAmount) / OfficialAmount : null;
            var changed = prices?.Changed(game) == true;
            var fresh = !stale && !changed && prices != null && !prices.NeedsHistory(DateTime.UtcNow, historyHours) &&
                prices.Fetched >= DateTime.UtcNow.AddMinutes(-interval - 15);
            var stillListed = !stale && !changed && prices?.HasBaseline == true &&
                game.PublishedPrice.HasValue && current?.Amount == game.PublishedPrice &&
                snapshot.Fetched >= DateTime.UtcNow.AddMinutes(-interval - 15) && !prices.NeedsHistory(DateTime.UtcNow, historyHours);
            Interesting = (fresh || stillListed) && !Excluded && OfferRules.IsOffer(list, current, low);
            Observed = current?.Date.ToLocalTime().ToString("g") ?? "—";
            HistoricalDate = low?.Date.ToLocalTime().ToString("g") ?? "—";
            Merchant = current?.Merchant ?? "—";
            PublishedAmount = game.PublishedPrice;
            Published = Money(game.PublishedPrice);
            var provisional = game.PublishedPrice.HasValue ? Format("ListPrice", Published) + " · " : "";
            Status = Excluded ? T("Owned") : Interesting ? (fresh ? T("InRange") : T("InRange") + " · " + T("Cache")) :
                game.Id == null ? T("NoId") : prices == null ? provisional + (stale ? T("Cache") : T("Pending")) :
                changed ? provisional + T("Unverified") : !fresh ? provisional + T("Cache") : current == null && low == null ? T("NoData") :
                current == null ? T("NoOffer") : low == null ? T("NoLow") : "";
        }

        internal Guid ListId { get; }
        internal string Url { get; }
        internal bool Owned { get; }
        internal bool Excluded { get; }
        internal bool Interesting { get; }
        public string Name { get; }
        public string ListName { get; }
        public decimal? OfficialAmount { get; }
        public decimal? CurrentAmount { get; }
        public string Variant { get; }
        public string Reference { get; }
        public string ReferenceDetails { get; }
        public decimal? AnnualAmount { get; }
        public string Annual => Money(AnnualAmount);
        public decimal? Difference { get; }
        public string Distance => Difference?.ToString("+0.# %;-0.# %;0 %") ?? "—";
        public decimal? LowAmount { get; }
        public decimal? SavingsRate { get; }
        public string Official => Money(OfficialAmount);
        public string Current => Money(CurrentAmount);
        public string Low => Money(LowAmount);
        public string Discount => SavingsRate?.ToString("0.# %") ?? "—";
        public string Merchant { get; }
        public string Observed { get; }
        public string HistoricalDate { get; }
        public decimal? PublishedAmount { get; }
        public string Published { get; }
        public string Status { get; }
        private static string Money(decimal? price) => price.HasValue ? price.Value.ToString("N2") + " €" : "—";
    }

    internal sealed class WatchView : UserControl
    {
        private sealed class ColumnDefinition
        {
            internal ColumnDefinition(string id, string label, string path, int width, string sort = null, bool visible = true)
            {
                Id = id;
                labelKey = label;
                Path = path;
                Width = width;
                Sort = sort ?? path;
                Visible = visible;
            }

            internal string Id { get; }
            private readonly string labelKey;
            internal string Label => T(labelKey);
            internal string Path { get; }
            internal int Width { get; }
            internal string Sort { get; }
            internal bool Visible { get; }
        }

        private static readonly ColumnDefinition[] Definitions =
        {
            new ColumnDefinition("game", "Title", nameof(WatchRow.Name), 245),
            new ColumnDefinition("official", "StorePrice", nameof(WatchRow.Official), 100, nameof(WatchRow.OfficialAmount)),
            new ColumnDefinition("current", "Card", nameof(WatchRow.Current), 130, nameof(WatchRow.CurrentAmount)),
            new ColumnDefinition("low", "Low", nameof(WatchRow.Low), 115, nameof(WatchRow.LowAmount)),
            new ColumnDefinition("annual", "Annual", nameof(WatchRow.Annual), 105, nameof(WatchRow.AnnualAmount)),
            new ColumnDefinition("distance", "AboveLow", nameof(WatchRow.Distance), 110, nameof(WatchRow.Difference)),
            new ColumnDefinition("variant", "Offer", nameof(WatchRow.Variant), 225),
            new ColumnDefinition("reference", "Compare", nameof(WatchRow.Reference), 125, visible: false),
            new ColumnDefinition("discount", "Discount", nameof(WatchRow.Discount), 95, nameof(WatchRow.SavingsRate)),
            new ColumnDefinition("merchant", "Shop", nameof(WatchRow.Merchant), 140),
            new ColumnDefinition("observed", "Observed", nameof(WatchRow.Observed), 140),
            new ColumnDefinition("low-date", "LowDate", nameof(WatchRow.HistoricalDate), 140),
            new ColumnDefinition("status", "Status", nameof(WatchRow.Status), 215),
            new ColumnDefinition("list", "List", nameof(WatchRow.ListName), 140, visible: false),
            new ColumnDefinition("published", "Published", nameof(WatchRow.Published), 135, nameof(WatchRow.PublishedAmount), visible: false)
        };

        internal static string ColumnLabel(string id) => Definitions.FirstOrDefault(column => column.Id == id)?.Label;

        internal static System.Collections.ObjectModel.ObservableCollection<ColumnPreference> NormalizeColumns(
            IEnumerable<ColumnPreference> saved)
        {
            var seen = new HashSet<string>();
            var ordered = (saved ?? Enumerable.Empty<ColumnPreference>())
                .Where(column => ColumnLabel(column?.Id) != null && seen.Add(column.Id))
                .Concat(Definitions.Where(column => seen.Add(column.Id))
                    .Select(column => new ColumnPreference { Id = column.Id, Visible = column.Visible }));
            var result = new System.Collections.ObjectModel.ObservableCollection<ColumnPreference>(ordered);
            // Keep the new reference columns next to the original minimum when upgrading a saved layout.
            if (saved != null && !saved.Any(c => c?.Id == "annual"))
            {
                var index = result.IndexOf(result.First(c => c.Id == "low"));
                result.Move(result.IndexOf(result.First(c => c.Id == "annual")), index + 1);
                if (!saved.Any(c => c?.Id == "distance"))
                    result.Move(result.IndexOf(result.First(c => c.Id == "distance")), index + 2);
            }
            return result;
        }

        private readonly ComboBox selector = new ComboBox { MinWidth = 160, DisplayMemberPath = "Name", SelectedValuePath = "Id" };
        private readonly TextBox search = new TextBox { MinWidth = 175 };
        private readonly CheckBox offers = new CheckBox { Content = T("DealsOnly") };
        private readonly CheckBox excluded = new CheckBox { Content = T("Ignored"), IsChecked = true };
        private readonly TextBlock status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        private readonly TextBlock count = new TextBlock { Margin = new Thickness(0, 0, 0, 6) };
        private readonly DataGrid grid;
        private readonly Button refresh;
        private readonly Button open;
        private List<WatchRow> rows = new List<WatchRow>();
        private bool updating;
        private string[] visibleColumns = Array.Empty<string>();

        internal WatchView(PriceWatcher plugin)
        {
            var layout = new DockPanel { Margin = new Thickness(16), LastChildFill = true };
            Content = layout;
            var header = new StackPanel();
            DockPanel.SetDock(header, Dock.Top);
            layout.Children.Add(header);
            var title = new TextBlock
            {
                Text = "AllKeyShop Price Watcher", FontSize = 25, FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 12)
            };
            header.Children.Add(title);
            var controls = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            header.Children.Add(controls);
            controls.Children.Add(selector);
            var searchLabel = new TextBlock
            {
                Text = T("Search"), Margin = new Thickness(12, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            controls.Children.Add(searchLabel);
            controls.Children.Add(search);
            foreach (var filter in new[] { offers, excluded })
            {
                filter.Margin = new Thickness(12, 0, 8, 0);
                filter.VerticalAlignment = VerticalAlignment.Center;
                controls.Children.Add(filter);
                filter.Click += (_, __) => Filter();
            }

            var actions = new WrapPanel();
            header.Children.Add(actions);
            refresh = SettingsView.Button(T("Refresh"), () => _ = plugin.RefreshAsync(Selected, true));
            open = SettingsView.Button(T("Open"), () => OpenSelected(plugin));
            actions.Children.Add(refresh);
            actions.Children.Add(open);
            foreach (var label in new[] { title, searchLabel, status, count })
                label.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            header.Children.Add(status);
            header.Children.Add(count);

            grid = new DataGrid
            {
                AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false,
                SelectionMode = DataGridSelectionMode.Single, EnableRowVirtualization = true,
                CanUserReorderColumns = false
            };
            layout.Children.Add(grid);
            grid.MouseDoubleClick += (_, e) =>
            {
                var source = e.OriginalSource as DependencyObject;
                if (source != null && ItemsControl.ContainerFromElement(grid, source) is DataGridRow) OpenSelected(plugin);
            };
            grid.SelectionChanged += (_, __) => open.IsEnabled = grid.SelectedItem != null;
            open.IsEnabled = false;
            selector.SelectionChanged += (_, __) => Filter();
            search.TextChanged += (_, __) => Filter();
        }

        private Guid? Selected => selector.SelectedValue is Guid id && id != Guid.Empty ? id : (Guid?)null;

        internal void Update(List<WatchList> lists, List<WatchRow> nextRows, string message, bool busy,
            IEnumerable<ColumnPreference> columns)
        {
            var selected = Selected;
            updating = true;
            SetColumns(columns);
            selector.ItemsSource = new[] { new WatchList { Id = Guid.Empty, Name = T("AllLists") } }.Concat(lists).ToList();
            selector.SelectedValue = selected.HasValue && lists.Any(l => l.Id == selected) ? selected.Value : Guid.Empty;
            rows = nextRows;
            status.Text = message;
            refresh.IsEnabled = !busy;
            updating = false;
            Filter();
        }

        private void Filter()
        {
            if (updating) return;
            var selected = Selected;
            var query = OfferRules.TitleKey(search.Text);
            var visible = rows.Where(r => (!selected.HasValue || selected == r.ListId) &&
                (excluded.IsChecked == true || !r.Excluded) && (offers.IsChecked != true || r.Interesting) &&
                OfferRules.TitleKey(r.Name).Contains(query)).ToList();
            grid.ItemsSource = visible;
            foreach (var column in grid.Columns.Where(c => c.SortDirection.HasValue))
            {
                var view = CollectionViewSource.GetDefaultView(grid.ItemsSource);
                if (view.SortDescriptions.Count == 0)
                    view.SortDescriptions.Add(new SortDescription(column.SortMemberPath, column.SortDirection.Value));
            }
            count.Text = Format("Count", visible.Count);
        }

        private void OpenSelected(PriceWatcher plugin)
        {
            if (grid.SelectedItem is WatchRow row) plugin.Open(row.Url);
        }

        private void SetColumns(IEnumerable<ColumnPreference> columns)
        {
            var ids = columns.Where(column => column.Visible).Select(column => column.Id).ToArray();
            if (visibleColumns.SequenceEqual(ids)) return;
            var sorted = grid.Columns.FirstOrDefault(column => column.SortDirection.HasValue);
            grid.Columns.Clear();
            foreach (var id in ids)
            {
                var definition = Definitions.First(column => column.Id == id);
                var column = SettingsView.Column(definition.Label, definition.Path, definition.Width);
                column.SortMemberPath = definition.Sort;
                if (sorted?.SortMemberPath == definition.Sort) column.SortDirection = sorted.SortDirection;
                if (id == "game")
                {
                    column.ElementStyle = new Style(typeof(TextBlock), DataGridTextColumn.DefaultElementStyle);
                    column.ElementStyle.Setters.Add(new Setter(ToolTipService.ToolTipProperty, new Binding(nameof(WatchRow.ListName))));
                }
                if (id == "distance" || id == "low-date")
                {
                    column.ElementStyle = new Style(typeof(TextBlock), DataGridTextColumn.DefaultElementStyle);
                    column.ElementStyle.Setters.Add(new Setter(ToolTipService.ToolTipProperty, new Binding(nameof(WatchRow.ReferenceDetails))));
                }
                if (id == "discount")
                    column.Header = new TextBlock
                    {
                        Text = definition.Label,
                        ToolTip = T("SavingsTip")
                    };
                grid.Columns.Add(column);
            }
            visibleColumns = ids;
        }
    }
}

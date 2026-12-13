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
            lists.IsSynchronizedWithCurrentItem = false;
            layout.Children.Add(lists);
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
            AddNumber(nameof(NetworkOptions.PauseMinutes));
            AddNumber(nameof(NetworkOptions.MaxPauseMinutes));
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

    }

    internal sealed class WatchRow
    {
        internal WatchRow(WatchList list, ListSnapshot snapshot, WishlistGame game, GamePrices prices,
            HashSet<string> owned, int interval, bool stale, DateTime now)
        {
            ListId = list.Id;
            ListName = list.Name;
            Name = game.Name;
            Url = game.Url;
            Owned = owned.Contains(OfferRules.TitleKey(game.Name));
            Excluded = list.IgnoreOwned && Owned;
            var current = game.ListPrice();
            var low = prices?.Minimum(now);
            CurrentAmount = current?.Amount;
            OfficialAmount = game.OfficialPrice;
            OfficialStore = game.OfficialStore ?? "—";
            DiscountPercent = game.DiscountPercent;
            MetacriticScore = game.Metacritic;
            AnnualAmount = low?.Amount;
            Difference = low?.Amount > 0 ? (CurrentAmount - low.Amount) / low.Amount : null;
            ObservedAt = snapshot.Fetched;
            MinimumAt = low?.Date;
            ReferenceDetails = T("Annual") + " · " + HistoricalDate + " · " + T("PriceHint");
            var fresh = !stale && snapshot.Fetched >= now.AddMinutes(-interval - 15);
            Interesting = fresh && !Excluded && prices?.NeedsAnnual(now) == false && OfferRules.IsOffer(list, current, low);
            Status = Excluded ? T("Owned") : game.Id == null ? T("NoId") :
                !fresh ? T("Cache") : current == null ? T("NoData") :
                prices == null || prices.NeedsAnnual(now) ? T("Pending") :
                low == null ? T("NoLow") : Interesting ? T("InRange") : "";
        }

        internal Guid ListId { get; }
        internal string Url { get; }
        internal bool Owned { get; }
        internal bool Excluded { get; }
        internal bool Interesting { get; }
        public string Name { get; }
        public string ListName { get; }
        public decimal? CurrentAmount { get; }
        public string ReferenceDetails { get; }
        public decimal? AnnualAmount { get; }
        public string Annual => Money(AnnualAmount);
        public decimal? Difference { get; }
        public string Distance => Difference?.ToString("+0.# %;-0.# %;0 %") ?? "—";
        public string Current => Money(CurrentAmount);
        public decimal? OfficialAmount { get; }
        public string Official => Money(OfficialAmount);
        public string OfficialStore { get; }
        public int? DiscountPercent { get; }
        public string Discount => DiscountPercent.HasValue ? DiscountPercent.Value + " %" : "—";
        public decimal? SavedAmount => OfficialAmount - CurrentAmount;
        public string Savings => Money(SavedAmount);
        public int? MetacriticScore { get; }
        public string Metacritic => MetacriticScore?.ToString() ?? "—";
        public decimal? DifferenceAmount => CurrentAmount - AnnualAmount;
        public string DifferenceMoney => DifferenceAmount?.ToString("+0.00 €;-0.00 €;0.00 €") ?? "—";
        public DateTime ObservedAt { get; }
        public DateTime? MinimumAt { get; }
        public string Observed => ObservedAt.ToLocalTime().ToString("g");
        public string HistoricalDate => MinimumAt?.ToLocalTime().ToString("g") ?? "—";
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
            new ColumnDefinition("official", "StorePrice", nameof(WatchRow.Official), 115, nameof(WatchRow.OfficialAmount)),
            new ColumnDefinition("official-store", "OfficialStore", nameof(WatchRow.OfficialStore), 145),
            new ColumnDefinition("current", "Published", nameof(WatchRow.Current), 115, nameof(WatchRow.CurrentAmount)),
            new ColumnDefinition("discount", "Discount", nameof(WatchRow.Discount), 110, nameof(WatchRow.DiscountPercent)),
            new ColumnDefinition("savings", "Savings", nameof(WatchRow.Savings), 105, nameof(WatchRow.SavedAmount)),
            new ColumnDefinition("metacritic", "Metacritic", nameof(WatchRow.Metacritic), 95, nameof(WatchRow.MetacriticScore)),
            new ColumnDefinition("annual", "Annual", nameof(WatchRow.Annual), 115, nameof(WatchRow.AnnualAmount)),
            new ColumnDefinition("distance", "AboveLow", nameof(WatchRow.Distance), 135, nameof(WatchRow.Difference)),
            new ColumnDefinition("difference", "Difference", nameof(WatchRow.DifferenceMoney), 120, nameof(WatchRow.DifferenceAmount)),
            new ColumnDefinition("low-date", "LowDate", nameof(WatchRow.HistoricalDate), 150, nameof(WatchRow.MinimumAt)),
            new ColumnDefinition("observed", "Observed", nameof(WatchRow.Observed), 165, nameof(WatchRow.ObservedAt)),
            new ColumnDefinition("status", "Status", nameof(WatchRow.Status), 155),
            new ColumnDefinition("list", "List", nameof(WatchRow.ListName), 140)
        };

        internal static string ColumnLabel(string id) => Definitions.FirstOrDefault(column => column.Id == id)?.Label;

        internal static System.Collections.ObjectModel.ObservableCollection<ColumnPreference> NormalizeColumns(
            IEnumerable<ColumnPreference> saved)
        {
            var seen = new HashSet<string>();
            var ordered = (saved ?? Enumerable.Empty<ColumnPreference>())
                .Where(column => ColumnLabel(column?.Id) != null && seen.Add(column.Id)).ToList();
            // Place new columns beside related prices without reordering saved columns.
            foreach (var definition in Definitions.Where(d => !seen.Contains(d.Id)))
            {
                var column = new ColumnPreference { Id = definition.Id, Visible = definition.Visible };
                var index = ordered.FindIndex(c => c.Id == "current");
                if (index >= 0 && (column.Id == "official" || column.Id == "official-store"))
                    ordered.Insert(index, column);
                else
                {
                    var previous = Array.IndexOf(Definitions, definition) - 1;
                    var anchor = previous < 0 ? -1 : ordered.FindIndex(c => c.Id == Definitions[previous].Id);
                    ordered.Insert(anchor < 0 ? ordered.Count : anchor + 1, column);
                }
            }
            var result = new System.Collections.ObjectModel.ObservableCollection<ColumnPreference>(ordered);
            // Migrate old layouts which had separate card and published price columns.
            if (saved != null && saved.Any(c => c?.Id == "published" && c.Visible))
                result.First(c => c.Id == "current").Visible = true;
            if (!result.Any(c => c.Visible))
                foreach (var column in result) column.Visible = column.Id != "list";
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
            grid.FrozenColumnCount = 0;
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
                if (id == "distance" || id == "difference" || id == "low-date")
                {
                    column.ElementStyle = new Style(typeof(TextBlock), DataGridTextColumn.DefaultElementStyle);
                    column.ElementStyle.Setters.Add(new Setter(ToolTipService.ToolTipProperty, new Binding(nameof(WatchRow.ReferenceDetails))));
                }
                grid.Columns.Add(column);
            }
            if (ids.FirstOrDefault() == "game") grid.FrozenColumnCount = 1;
            visibleColumns = ids;
        }
    }
}

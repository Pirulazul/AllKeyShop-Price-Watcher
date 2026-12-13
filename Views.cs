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
            var find = new Button { Content = "Buscar actualizaciones", Padding = new Thickness(8, 4, 8, 4),
                IsEnabled = updates != null };
            var mode = new ComboBox { ItemsSource = new[] { "No detectar actualizaciones", "Detectar", "Detectar e instalar" },
                MinWidth = 210, VerticalAlignment = VerticalAlignment.Center };
            mode.SetBinding(ComboBox.SelectedIndexProperty, Edit(nameof(Preferences.UpdateMode)));
            updateRow.Children.Add(find);
            updateRow.Children.Add(new Label { Content = "Acción por defecto", Target = mode, Margin = new Thickness(8, 0, 0, 0) });
            updateRow.Children.Add(mode);
            layout.Children.Add(updateRow);
            var installed = "Versión instalada " + PluginUpdates.Installed.ToString(3);
            var updateStatus = new TextBlock { Text = installed, Margin = new Thickness(0, 4, 0, 12), TextWrapping = TextWrapping.Wrap };
            layout.Children.Add(updateStatus);
            find.Click += async (_, __) =>
            {
                find.IsEnabled = false;
                updateStatus.Text = installed + " · Buscando…";
                try { updateStatus.Text = installed + " · " + await updates.Search(true); }
                finally { find.IsEnabled = true; }
            };

            layout.Children.Add(Check("Actualizar al iniciar Playnite", nameof(Preferences.Startup)));
            layout.Children.Add(Check("Activar notificaciones nativas", nameof(Preferences.Notify)));

            layout.Children.Add(Check("Activar actualización periódica general", nameof(Preferences.UseGeneralInterval)));
            layout.Children.Add(new TextBlock { Text = "Intervalo general (minutos)" });
            interval = new TextBox { Width = 90, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 3, 0, 12) };
            interval.SetBinding(TextBox.TextProperty, Edit(nameof(Preferences.Interval)));
            interval.SetBinding(IsEnabledProperty, nameof(Preferences.UseGeneralInterval));
            layout.Children.Add(interval);

            var actions = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            layout.Children.Add(actions);
            actions.Children.Add(Button("Añadir lista", () =>
            {
                var list = new WatchList();
                this.preferences().Lists.Add(list);
                lists.SelectedItem = list;
                lists.ScrollIntoView(list);
            }));
            actions.Children.Add(Button("Quitar lista", () =>
            {
                if (lists.SelectedItem is WatchList list) this.preferences().Lists.Remove(list);
            }));
            actions.Children.Add(Button("Subir", () => Move(-1)));
            actions.Children.Add(Button("Bajar", () => Move(1)));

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
            lists.Columns.Add(Column("Nombre", nameof(WatchList.Name), 130, true));
            lists.Columns.Add(Column("URL pública", nameof(WatchList.Url), 260, true));
            lists.Columns.Add(Toggle("Activa", nameof(WatchList.Enabled)));
            lists.Columns.Add(Toggle("Ignorar en propiedad", nameof(WatchList.IgnoreOwned)));
            lists.Columns.Add(Toggle("Avisos", nameof(WatchList.Notify)));
            lists.Columns.Add(Column("Margen %", nameof(WatchList.Margin), 80, true));
            lists.Columns.Add(Column("Margen €", nameof(WatchList.AbsoluteMargin), 80, true));
            lists.Columns.Add(Column("Minutos", nameof(WatchList.Interval), 75, true));
            lists.Columns.Add(new DataGridComboBoxColumn
            {
                Header = "Vendedores",
                ItemsSource = SellerOption.Options,
                DisplayMemberPath = nameof(SellerOption.Label),
                SelectedValuePath = nameof(SellerOption.Value),
                SelectedValueBinding = Edit(nameof(WatchList.Sellers)),
                Width = 135
            });
            lists.IsSynchronizedWithCurrentItem = false;
            layout.Children.Add(lists);
            var filters = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            filters.DataContext = null;
            filters.Children.Add(Choice("Comparar con", nameof(WatchList.AnnualLow),
                new[] { new { Label = "Mejor histórico", Value = false }, new { Label = "Mejor 1 año", Value = true } }));
            filters.Children.Add(Choice("Plataforma", nameof(WatchList.Platform), new[] {
                "Todas", "Steam", "GOG", "Epic Games", "Windows", "Xbox/PC", "Xbox", "Ubisoft Connect", "Editor" }));
            filters.Children.Add(Choice("Región", nameof(WatchList.Region), new[] {
                "Todas", "Global + Europa", "Global", "Europa", "España", "ROW" }));
            filters.Children.Add(Choice("Edición", nameof(WatchList.Edition), new[] {
                "Todas", "Standard", "Deluxe", "Ultimate", "Early Access", "Uncut", "Bundle" }, true));
            filters.Children.Add(Check("Incluir regalos", nameof(WatchList.IncludeGifts)));
            layout.Children.Add(new TextBlock { Text = "Filtros de la lista seleccionada", FontWeight = FontWeights.SemiBold,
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
                Text = "Doble clic para editar. Las listas con intervalo 0 siguen la actualización periódica general. " +
                    "Las listas con intervalo propio se actualizan con ese intervalo. Margen en euros 0 desactiva ese umbral. " +
                    "Tarjeta con comisiones en EUR. Se excluyen cuentas. Puedes escribir otra edición. Los mínimos abarcan todas las variantes admitidas por los filtros y pueden tener otras comisiones.",
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0)
            });
            var columnPanel = new StackPanel();
            var section = new Expander { Content = columnPanel, IsExpanded = false,
                Header = "Columnas del panel", Margin = new Thickness(0, 16, 0, 6) };
            layout.Children.Add(section);
            var columns = new DataGrid
            {
                AutoGenerateColumns = false, CanUserAddRows = false, CanUserDeleteRows = false,
                CanUserSortColumns = false, CanUserReorderColumns = false, MaxHeight = 290,
                SelectionMode = DataGridSelectionMode.Single
            };
            columns.Columns.Add(Toggle("Mostrar", nameof(ColumnPreference.Visible)));
            columns.Columns.Add(Column("Columna", nameof(ColumnPreference.Label), 180));
            columns.SetBinding(ItemsControl.ItemsSourceProperty, nameof(Preferences.Columns));
            var columnActions = new WrapPanel();
            columnActions.Children.Add(Button("Subir columna", () => MoveColumn(columns, -1)));
            columnActions.Children.Add(Button("Bajar columna", () => MoveColumn(columns, 1)));
            columnPanel.Children.Add(columnActions);
            columnPanel.Children.Add(columns);
            columnGrid = columns;
            Loaded += (_, __) => Bind();
        }

        private readonly DataGrid columnGrid;

        internal void Bind()
        {
            DataContext = preferences();
            lists.ItemsSource = ((Preferences)DataContext).Lists;
            if (lists.SelectedIndex < 0 && lists.Items.Count > 0) lists.SelectedIndex = 0;
        }

        private static FrameworkElement Choice(string caption, string property, System.Collections.IEnumerable values,
            bool editable = false)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 0, 12, 8) };
            panel.Children.Add(new TextBlock { Text = caption });
            var box = new ComboBox { MinWidth = 138, ItemsSource = values, IsEditable = editable };
            if (property == nameof(WatchList.AnnualLow))
            {
                box.DisplayMemberPath = "Label";
                box.SelectedValuePath = "Value";
            }
            box.SetBinding(editable ? ComboBox.TextProperty : ComboBox.SelectedValueProperty, Edit(property));
            panel.Children.Add(box);
            return panel;
        }

        internal bool Commit() => lists.CommitEdit(DataGridEditingUnit.Cell, true) &&
            lists.CommitEdit(DataGridEditingUnit.Row, true) &&
            columnGrid.CommitEdit(DataGridEditingUnit.Cell, true) &&
            columnGrid.CommitEdit(DataGridEditingUnit.Row, true) && !Validation.GetHasError(interval);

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
                Width = width, IsReadOnly = !edit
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
            public static readonly SellerOption[] Options =
            {
                new SellerOption { Value = SellerScope.All, Label = "Todos" },
                new SellerOption { Value = SellerScope.Official, Label = "Oficiales" },
                new SellerOption { Value = SellerScope.Resellers, Label = "Revendedores" }
            };
        }
    }

    internal sealed class WatchRow
    {
        internal WatchRow(WatchList list, ListSnapshot snapshot, WishlistGame game, GamePrices prices,
            HashSet<string> owned, int interval, bool stale)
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
            Reference = list.AnnualLow ? "Mejor 1 año" : "Mejor histórico";
            ReferenceDetails = Reference + " · " + (low?.Description ?? "Sin observaciones") +
                " · " + (low?.Merchant ?? "—") + " · " + (low?.Date.ToLocalTime().ToString("g") ?? "—");
            OfficialAmount = prices?.Current(list, true)?.Amount;
            CurrentAmount = current?.Amount;
            LowAmount = history?.Amount;
            Difference = low?.Amount > 0 ? (CurrentAmount - low.Amount) / low.Amount : null;
            SavingsRate = OfficialAmount > 0 ? (OfficialAmount - CurrentAmount) / OfficialAmount : null;
            var changed = prices?.Changed(game) == true;
            var fresh = !stale && !changed && prices != null && !prices.NeedsHistory(DateTime.UtcNow) &&
                prices.Fetched >= DateTime.UtcNow.AddMinutes(-interval - 15);
            var stillListed = !stale && !changed && prices?.HasBaseline == true &&
                game.PublishedPrice.HasValue && current?.Amount == game.PublishedPrice &&
                snapshot.Fetched >= DateTime.UtcNow.AddMinutes(-interval - 15) && !prices.NeedsHistory(DateTime.UtcNow);
            Interesting = (fresh || stillListed) && !Excluded && OfferRules.IsOffer(list, current, low);
            Observed = current?.Date.ToLocalTime().ToString("g") ?? "—";
            HistoricalDate = low?.Date.ToLocalTime().ToString("g") ?? "—";
            Merchant = current?.Merchant ?? "—";
            PublishedAmount = game.PublishedPrice;
            Published = Money(game.PublishedPrice);
            var provisional = game.PublishedPrice.HasValue ? "Lista: " + Published + " · " : "";
            Status = Excluded ? "En propiedad · ignorado" : Interesting ? (fresh ? "En el margen" : "En el margen · caché") :
                game.Id == null ? "Sin identificador" : prices == null ? provisional + (stale ? "En caché" : "Pendiente") :
                changed ? provisional + "Por verificar" : !fresh ? provisional + "En caché" : current == null && low == null ? "Sin datos publicados" :
                current == null ? "Sin oferta compatible" : low == null ? "Sin mínimo" : "";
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
                Label = label;
                Path = path;
                Width = width;
                Sort = sort ?? path;
                Visible = visible;
            }

            internal string Id { get; }
            internal string Label { get; }
            internal string Path { get; }
            internal int Width { get; }
            internal string Sort { get; }
            internal bool Visible { get; }
        }

        private static readonly ColumnDefinition[] Definitions =
        {
            new ColumnDefinition("game", "Nombre del juego", nameof(WatchRow.Name), 245),
            new ColumnDefinition("official", "Precio oficial", nameof(WatchRow.Official), 100, nameof(WatchRow.OfficialAmount)),
            new ColumnDefinition("current", "Tarjeta", nameof(WatchRow.Current), 130, nameof(WatchRow.CurrentAmount)),
            new ColumnDefinition("low", "Mejor histórico", nameof(WatchRow.Low), 115, nameof(WatchRow.LowAmount)),
            new ColumnDefinition("annual", "Mejor 1 año", nameof(WatchRow.Annual), 105, nameof(WatchRow.AnnualAmount)),
            new ColumnDefinition("distance", "Sobre mínimo", nameof(WatchRow.Distance), 110, nameof(WatchRow.Difference)),
            new ColumnDefinition("variant", "Oferta", nameof(WatchRow.Variant), 225),
            new ColumnDefinition("reference", "Comparar con", nameof(WatchRow.Reference), 125, visible: false),
            new ColumnDefinition("discount", "Descuento", nameof(WatchRow.Discount), 95, nameof(WatchRow.SavingsRate)),
            new ColumnDefinition("merchant", "Tienda", nameof(WatchRow.Merchant), 140),
            new ColumnDefinition("observed", "Última observación", nameof(WatchRow.Observed), 140),
            new ColumnDefinition("low-date", "Fecha referencia", nameof(WatchRow.HistoricalDate), 140),
            new ColumnDefinition("status", "Estado", nameof(WatchRow.Status), 215),
            new ColumnDefinition("list", "Lista", nameof(WatchRow.ListName), 140, visible: false),
            new ColumnDefinition("published", "Publicado en lista", nameof(WatchRow.Published), 135, nameof(WatchRow.PublishedAmount), visible: false)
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
        private readonly CheckBox offers = new CheckBox { Content = "Solo ofertas" };
        private readonly CheckBox excluded = new CheckBox { Content = "Mostrar juegos ignorados", IsChecked = true };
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
                Text = "Buscar juego", Margin = new Thickness(12, 0, 6, 0),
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
            refresh = SettingsView.Button("Actualizar", () => _ = plugin.RefreshAsync(Selected, true));
            open = SettingsView.Button("Abrir en AllKeyShop", () => OpenSelected(plugin));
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
            selector.ItemsSource = new[] { new WatchList { Id = Guid.Empty, Name = "Todas las listas" } }.Concat(lists).ToList();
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
            count.Text = visible.Count + " juegos · Tarjeta en EUR · Los mínimos agrupan las variantes admitidas y pueden incluir otras comisiones.";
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
                        ToolTip = "Porcentaje ahorrado respecto al precio oficial. De 50 € a 30 €, ahorras un 40 %."
                    };
                grid.Columns.Add(column);
            }
            visibleColumns = ids;
        }
    }
}

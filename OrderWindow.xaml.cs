using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;

namespace ChudoObuv
{
    /// <summary>
    /// Одно окно для трёх режимов:
    /// Create — оформление нового заказа, View — просмотр состава, Edit — редактирование (администратор).
    /// </summary>
    public partial class OrderWindow : Window
    {
        // порядковые номера колонок в DataGrid (см. OrderWindow.xaml)
        private const int ColQtyView = 3;
        private const int ColQtyEdit = 4;
        private const int ColDelete = 6;

        private readonly OrderWindowMode _mode;
        private readonly int? _orderId;
        private readonly ObservableCollection<OrderLine> _lines;
        private readonly Dictionary<int, int> _original = new Dictionary<int, int>();   // StockItemId → уже заказано
        private List<ProductVm> _products;

        public OrderWindow(OrderWindowMode mode, int? orderId, IEnumerable<OrderLine> initialLines)
        {
            InitializeComponent();
            _mode = mode;
            _orderId = orderId;

            _lines = new ObservableCollection<OrderLine>(initialLines ?? new List<OrderLine>());
            LinesGrid.ItemsSource = _lines;

            if (mode == OrderWindowMode.Create)
            {
                SetupCreate();
            }
            else if (!SetupExisting())
            {
                // заказ не загрузился — окно закроем сразу после показа
                Loaded += (s, e) => Close();
                return;
            }

            ApplyMode();
            RefreshTotal();
        }

        /// <summary>Текущие строки (чтобы сохранить корзину, если окно закрыли без оформления).</summary>
        public List<OrderLine> CurrentLines
        {
            get { return _lines.ToList(); }
        }

        // ------------------------------------------------------------ настройка режимов

        private void SetupCreate()
        {
            HeaderText.Text = "Оформление заказа";
            Title = "Чудо Обувь — Оформление заказа";
            DateBox.SelectedDate = DateTime.Today;

            if (Session.Role == AppRole.Client && Session.User != null)
            {
                // авторизованный пользователь заказывает для себя
                LastNameBox.Text = Session.User.LastName;
                FirstNameBox.Text = Session.User.FirstName;
                MiddleNameBox.Text = Session.User.MiddleName;
            }
        }

        private bool SetupExisting()
        {
            OrderData order;
            try
            {
                order = Db.LoadOrder(_orderId.Value);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось загрузить заказ:\n" + ex.Message, "Чудо Обувь",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return false;
            }

            DateBox.SelectedDate = order.OrderDate;
            LastNameBox.Text = order.LastName;
            FirstNameBox.Text = order.FirstName;
            MiddleNameBox.Text = order.MiddleName;

            foreach (var line in order.Lines)
            {
                _lines.Add(line);
                _original[line.StockItemId] = line.Quantity;
            }

            if (_mode == OrderWindowMode.View)
            {
                HeaderText.Text = "Состав заказа № " + order.OrderId;
                Title = "Чудо Обувь — Состав заказа № " + order.OrderId;
            }
            else
            {
                HeaderText.Text = "Редактирование заказа № " + order.OrderId;
                Title = "Чудо Обувь — Редактирование заказа № " + order.OrderId;
                SaveBtn.Content = "Сохранить изменения";
            }
            return true;
        }

        private void ApplyMode()
        {
            bool view = _mode == OrderWindowMode.View;
            bool client = _mode == OrderWindowMode.Create && Session.Role == AppRole.Client;

            // ФИО и дату нельзя менять в режиме просмотра; авторизованный пользователь заказывает на себя сегодняшним числом
            LastNameBox.IsReadOnly = view || client;
            FirstNameBox.IsReadOnly = view || client;
            MiddleNameBox.IsReadOnly = view || client;
            DateBox.IsEnabled = !(view || client);

            LinesGrid.Columns[ColQtyView].Visibility = view ? Visibility.Visible : Visibility.Collapsed;
            LinesGrid.Columns[ColQtyEdit].Visibility = view ? Visibility.Collapsed : Visibility.Visible;
            LinesGrid.Columns[ColDelete].Visibility = view ? Visibility.Collapsed : Visibility.Visible;

            AddBtn.Visibility = view ? Visibility.Collapsed : Visibility.Visible;
            SaveBtn.Visibility = view ? Visibility.Collapsed : Visibility.Visible;
            CloseBtn.Content = view ? "Закрыть" : "Отмена";
        }

        private void RefreshTotal()
        {
            decimal total = _lines.Sum(l => l.Sum);
            TotalText.Text = "Итого: " + Fmt.Money(total);
        }

        private void ShowError(string text)
        {
            ErrorText.Text = text;
        }

        // ------------------------------------------------------------ строки заказа

        private static OrderLine LineOf(object sender)
        {
            var element = sender as FrameworkElement;
            return element == null ? null : element.DataContext as OrderLine;
        }

        private void Plus_Click(object sender, RoutedEventArgs e)
        {
            ShowError(string.Empty);
            var line = LineOf(sender);
            if (line == null) return;

            if (line.Quantity < line.MaxQty)
                line.Quantity++;
            else
                ShowError("Больше " + line.MaxQty + " шт. заказать нельзя — столько доступно на складе.");
            RefreshTotal();
        }

        private void Minus_Click(object sender, RoutedEventArgs e)
        {
            ShowError(string.Empty);
            var line = LineOf(sender);
            if (line == null) return;

            if (line.Quantity > 1) line.Quantity--;
            RefreshTotal();
        }

        private void RemoveLine_Click(object sender, RoutedEventArgs e)
        {
            ShowError(string.Empty);
            var line = LineOf(sender);
            if (line == null) return;

            _lines.Remove(line);
            RefreshTotal();
        }

        private int Remaining(int stockItemId, int stockQuantity)
        {
            int already;
            _original.TryGetValue(stockItemId, out already);   // при редактировании свой заказ уже «держит» часть склада
            int inLines = _lines.Where(l => l.StockItemId == stockItemId).Sum(l => l.Quantity);
            return stockQuantity + already - inLines;
        }

        private void AddBtn_Click(object sender, RoutedEventArgs e)
        {
            ShowError(string.Empty);
            try
            {
                _products = Db.LoadProducts();   // актуальные остатки
            }
            catch (Exception ex)
            {
                ShowError("Не удалось загрузить каталог: " + ex.Message);
                return;
            }

            var win = new AddItemWindow(_products, null, Remaining) { Owner = this };
            if (win.ShowDialog() == true)
            {
                OrderLine.AddOrMerge(_lines, win.Result);
                RefreshTotal();
            }
        }

        // ------------------------------------------------------------ сохранение

        private void SaveBtn_Click(object sender, RoutedEventArgs e)
        {
            ShowError(string.Empty);

            string last = LastNameBox.Text.Trim();
            string first = FirstNameBox.Text.Trim();

            if (last.Length == 0 || first.Length == 0)
            {
                ShowError("Укажите фамилию и имя клиента.");
                return;
            }
            if (DateBox.SelectedDate == null)
            {
                ShowError("Укажите дату заказа.");
                return;
            }
            if (_lines.Count == 0)
            {
                ShowError("Добавьте в заказ хотя бы одну позицию.");
                return;
            }

            var data = new OrderData
            {
                OrderId = _orderId ?? 0,
                OrderDate = DateBox.SelectedDate.Value,
                LastName = last,
                FirstName = first,
                MiddleName = MiddleNameBox.Text.Trim(),
                Lines = _lines.ToList()
            };

            try
            {
                if (_mode == OrderWindowMode.Create)
                {
                    int id = Db.CreateOrder(data);
                    MessageBox.Show("Заказ № " + id + " оформлен.", "Чудо Обувь",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else
                {
                    Db.UpdateOrder(data);
                    MessageBox.Show("Изменения в заказе № " + data.OrderId + " сохранены.", "Чудо Обувь",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                }
                DialogResult = true;
            }
            catch (StockException ex)
            {
                ShowError(ex.Message);
            }
            catch (Exception ex)
            {
                ShowError("Не удалось сохранить заказ: " + ex.Message);
            }
        }
    }
}

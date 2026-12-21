using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace ChudoObuv
{
    public partial class MainWindow : Window
    {
        private const string AllCategories = "Все категории";
        private const string AllSubcategories = "Все подкатегории";

        private List<ProductVm> _all = new List<ProductVm>();
        private bool _ready;   // пока false — обработчики фильтров ничего не делают

        public MainWindow()
        {
            InitializeComponent();
            SetupByRole();
            LoadInitial();
        }

        // ------------------------------------------------------------ роли

        private void SetupByRole()
        {
            if (Session.User == null)
            {
                UserText.Text = "Вы вошли как гость. Чтобы искать, фильтровать и заказывать обувь, войдите в систему.";
                LogoutBtn.Content = "Войти";
            }
            else
            {
                UserText.Text = Session.User.FullName + " — " + Session.User.RoleName;
            }

            FilterPanel.Visibility = Session.CanFilter ? Visibility.Visible : Visibility.Collapsed;
            OrdersBtn.Visibility = Session.CanViewOrders ? Visibility.Visible : Visibility.Collapsed;
            StatsBtn.Visibility = Session.CanViewOrders ? Visibility.Visible : Visibility.Collapsed;   // менеджер и администратор
            CartBtn.Visibility = Session.CanOrder ? Visibility.Visible : Visibility.Collapsed;
            UpdateCartButton();
        }

        private void UpdateCartButton()
        {
            int pairs = Session.Cart.Sum(l => l.Quantity);
            CartBtn.Content = pairs > 0 ? "Мой заказ (" + pairs + ")" : "Мой заказ";
        }

        // ------------------------------------------------------------ загрузка данных

        private void LoadInitial()
        {
            try
            {
                _all = Db.LoadProducts();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось загрузить каталог:\n" + ex.Message, "Чудо Обувь",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                _all = new List<ProductVm>();
            }

            FillCategories();
            _ready = true;
            ApplyFilter();
        }

        /// <summary>Перечитывает товары (после оформления заказа остатки изменились), фильтры сохраняются.</summary>
        private void ReloadProducts()
        {
            try
            {
                _all = Db.LoadProducts();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось обновить каталог:\n" + ex.Message, "Чудо Обувь",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            ApplyFilter();
        }

        private void FillCategories()
        {
            var cats = _all.Select(p => p.Category).Distinct().OrderBy(c => c).ToList();
            cats.Insert(0, AllCategories);
            CategoryBox.ItemsSource = cats;
            CategoryBox.SelectedIndex = 0;
            FillSubcategories();
        }

        private void FillSubcategories()
        {
            string cat = CategoryBox.SelectedItem as string;
            IEnumerable<ProductVm> source = _all;
            if (cat != null && cat != AllCategories) source = source.Where(p => p.Category == cat);

            var subs = source.Select(p => p.Subcategory).Distinct().OrderBy(s => s).ToList();
            subs.Insert(0, AllSubcategories);
            SubcategoryBox.ItemsSource = subs;
            SubcategoryBox.SelectedIndex = 0;
        }

        // ------------------------------------------------------------ фильтрация, поиск, сортировка

        private void ApplyFilter()
        {
            IEnumerable<ProductVm> q = _all;

            if (Session.CanFilter)
            {
                string cat = CategoryBox.SelectedItem as string;
                if (cat != null && cat != AllCategories) q = q.Where(p => p.Category == cat);

                string sub = SubcategoryBox.SelectedItem as string;
                if (sub != null && sub != AllSubcategories) q = q.Where(p => p.Subcategory == sub);

                string[] words = SearchBox.Text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (words.Length > 0)
                {
                    q = q.Where(p => words.All(w =>
                        p.SearchText.IndexOf(w, StringComparison.CurrentCultureIgnoreCase) >= 0));
                }

                switch (SortBox.SelectedIndex)
                {
                    case 1: q = q.OrderByDescending(p => p.Name); break;
                    case 2: q = q.OrderBy(p => p.Price).ThenBy(p => p.Name); break;
                    case 3: q = q.OrderByDescending(p => p.Price).ThenBy(p => p.Name); break;
                    case 4: q = q.OrderBy(p => p.TotalQuantity).ThenBy(p => p.Name); break;
                    case 5: q = q.OrderByDescending(p => p.TotalQuantity).ThenBy(p => p.Name); break;
                    default: q = q.OrderBy(p => p.Name); break;
                }
            }

            var result = q.ToList();
            ProductList.ItemsSource = result;
            EmptyText.Visibility = result.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            CountText.Text = "Показано товаров: " + result.Count + " из " + _all.Count +
                             "   ·   Красным выделены модели, которых осталось 3 пары и меньше";
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_ready) return;
            ApplyFilter();
        }

        private void CategoryBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_ready) return;
            _ready = false;
            FillSubcategories();
            _ready = true;
            ApplyFilter();
        }

        private void Filter_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_ready) return;
            ApplyFilter();
        }

        private void ResetBtn_Click(object sender, RoutedEventArgs e)
        {
            _ready = false;
            SearchBox.Text = string.Empty;
            CategoryBox.SelectedIndex = 0;
            FillSubcategories();
            SortBox.SelectedIndex = 0;
            _ready = true;
            ApplyFilter();
        }

        // ------------------------------------------------------------ заказ

        private void AddToOrder_Click(object sender, RoutedEventArgs e)
        {
            var product = (sender as FrameworkElement)?.DataContext as ProductVm;
            if (product == null) return;

            var win = new AddItemWindow(_all, product, RemainingForCart) { Owner = this };
            if (win.ShowDialog() == true)
            {
                OrderLine.AddOrMerge(Session.Cart, win.Result);
                UpdateCartButton();
            }
        }

        /// <summary>Сколько ещё можно добавить по товарной позиции с учётом корзины.</summary>
        private int RemainingForCart(int stockItemId, int stockQuantity)
        {
            int inCart = Session.Cart.Where(l => l.StockItemId == stockItemId).Sum(l => l.Quantity);
            return stockQuantity - inCart;
        }

        private void CartBtn_Click(object sender, RoutedEventArgs e)
        {
            var win = new OrderWindow(OrderWindowMode.Create, null, Session.Cart) { Owner = this };
            bool saved = win.ShowDialog() == true;

            if (saved)
            {
                Session.Cart.Clear();
                ReloadProducts();
            }
            else
            {
                // пользователь мог удалить строки или изменить количество — запоминаем
                var current = win.CurrentLines;
                Session.Cart.Clear();
                Session.Cart.AddRange(current);
            }
            UpdateCartButton();
        }

        private void OrdersBtn_Click(object sender, RoutedEventArgs e)
        {
            new OrdersWindow { Owner = this }.ShowDialog();
            ReloadProducts();   // остатки могли измениться (создание, правка, удаление заказов)
        }

        private void StatsBtn_Click(object sender, RoutedEventArgs e)
        {
            new StatisticsWindow { Owner = this }.ShowDialog();
        }

        private void LogoutBtn_Click(object sender, RoutedEventArgs e)
        {
            Session.Logout();
            new LoginWindow().Show();
            Close();
        }
    }
}

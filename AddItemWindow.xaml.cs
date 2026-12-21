using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace ChudoObuv
{
    /// <summary>Вариант размера в списке: товарная позиция и сколько ещё можно добавить.</summary>
    public class SizeOption
    {
        public StockSize Stock { get; set; }
        public int Remaining { get; set; }

        public string Display
        {
            get { return "Размер " + Stock.SizeText + " — доступно " + Remaining + " шт."; }
        }
    }

    public partial class AddItemWindow : Window
    {
        private readonly Func<int, int, int> _remaining;

        /// <summary>Выбранная позиция (заполняется после нажатия «Добавить»).</summary>
        public OrderLine Result { get; private set; }

        /// <param name="products">Все товары каталога.</param>
        /// <param name="selected">Заранее выбранный товар или null.</param>
        /// <param name="remaining">Функция (StockItemId, остаток на складе) → сколько ещё можно добавить.</param>
        public AddItemWindow(List<ProductVm> products, ProductVm selected, Func<int, int, int> remaining)
        {
            InitializeComponent();
            _remaining = remaining;

            ProductBox.ItemsSource = products;
            if (selected != null)
            {
                ProductBox.SelectedItem = selected;
                ProductBox.IsEnabled = false;
            }
            else if (products.Count > 0)
            {
                ProductBox.SelectedIndex = 0;
            }
        }

        private void ProductBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var product = ProductBox.SelectedItem as ProductVm;
            var options = new List<SizeOption>();

            if (product != null)
            {
                foreach (var s in product.Sizes)
                {
                    int rest = _remaining(s.StockItemId, s.Quantity);
                    if (rest > 0) options.Add(new SizeOption { Stock = s, Remaining = rest });
                }
            }

            SizeBox.ItemsSource = options;
            if (options.Count > 0) SizeBox.SelectedIndex = 0;

            ErrorText.Text = string.Empty;
            InfoText.Text = product == null
                ? string.Empty
                : (options.Count == 0 ? "Для этой модели нет доступных размеров." : "Цена за пару: " + product.PriceText);
        }

        private void OkBtn_Click(object sender, RoutedEventArgs e)
        {
            ErrorText.Text = string.Empty;

            var product = ProductBox.SelectedItem as ProductVm;
            var option = SizeBox.SelectedItem as SizeOption;

            if (product == null) { ErrorText.Text = "Выберите товар."; return; }
            if (option == null) { ErrorText.Text = "Выберите размер."; return; }

            int qty;
            if (!int.TryParse(QtyBox.Text.Trim(), out qty) || qty < 1)
            {
                ErrorText.Text = "Количество должно быть целым числом не меньше 1.";
                return;
            }
            if (qty > option.Remaining)
            {
                ErrorText.Text = "Доступно только " + option.Remaining + " шт. этого размера.";
                return;
            }

            Result = new OrderLine
            {
                StockItemId = option.Stock.StockItemId,
                ProductId = product.ProductId,
                ProductName = product.Name,
                SizeValue = option.Stock.SizeValue,
                UnitPrice = product.Price,
                Quantity = qty,
                MaxQty = option.Remaining
            };
            DialogResult = true;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace ChudoObuv
{
    /// <summary>
    /// Статистика заказов (менеджер и администратор).
    /// Сумма заказа в базе не хранится: её считает представление vw_OrderSummary
    /// как сумму «количество × цена за единицу» по строкам заказа.
    /// Заказ без позиций имеет сумму 0. Показатели пересчитываются при каждом открытии окна.
    /// </summary>
    public partial class StatisticsWindow : Window
    {
        public StatisticsWindow()
        {
            InitializeComponent();
            LoadStatistics();
        }

        private void LoadStatistics()
        {
            List<OrderRow> orders;
            try
            {
                orders = Db.LoadOrders();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось загрузить заказы:\n" + ex.Message, "Чудо Обувь",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                orders = new List<OrderRow>();
            }

            OrdersGrid.ItemsSource = orders;

            int count = orders.Count;
            decimal total = orders.Sum(o => o.TotalAmount);
            decimal average = count == 0 ? 0m : Math.Round(total / count, 2, MidpointRounding.AwayFromZero);
            decimal max = count == 0 ? 0m : orders.Max(o => o.TotalAmount);
            decimal min = count == 0 ? 0m : orders.Min(o => o.TotalAmount);

            CountValue.Text = count.ToString();
            TotalValue.Text = Fmt.Money(total);
            AvgValue.Text = Fmt.Money(average);
            MaxValue.Text = Fmt.Money(max);
            MinValue.Text = Fmt.Money(min);
        }

        private void RefreshBtn_Click(object sender, RoutedEventArgs e)
        {
            LoadStatistics();
        }
    }
}

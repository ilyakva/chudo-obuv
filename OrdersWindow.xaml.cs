using System;
using System.Windows;
using System.Windows.Input;

namespace ChudoObuv
{
    /// <summary>Список заказов (менеджер и администратор).</summary>
    public partial class OrdersWindow : Window
    {
        public OrdersWindow()
        {
            InitializeComponent();

            // редактировать заказ может только администратор
            EditBtn.Visibility = Session.CanEditOrders ? Visibility.Visible : Visibility.Collapsed;
            LoadOrders();
        }

        private void LoadOrders()
        {
            try
            {
                var rows = Db.LoadOrders();
                OrdersGrid.ItemsSource = rows;
                CountText.Text = "Заказов: " + rows.Count;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось загрузить заказы:\n" + ex.Message, "Чудо Обувь",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private OrderRow SelectedOrder()
        {
            var row = OrdersGrid.SelectedItem as OrderRow;
            if (row == null)
            {
                MessageBox.Show("Выберите заказ в списке.", "Чудо Обувь",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            return row;
        }

        private void ShowComposition()
        {
            var row = SelectedOrder();
            if (row == null) return;
            new OrderWindow(OrderWindowMode.View, row.OrderId, null) { Owner = this }.ShowDialog();
        }

        private void CompositionBtn_Click(object sender, RoutedEventArgs e)
        {
            ShowComposition();
        }

        private void OrdersGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            // двойной клик только по строке (не по заголовку и не по пустому месту)
            var row = System.Windows.Controls.ItemsControl.ContainerFromElement(OrdersGrid, e.OriginalSource as DependencyObject)
                      as System.Windows.Controls.DataGridRow;
            if (row != null && OrdersGrid.SelectedItem != null) ShowComposition();
        }

        private void NewBtn_Click(object sender, RoutedEventArgs e)
        {
            var win = new OrderWindow(OrderWindowMode.Create, null, null) { Owner = this };
            if (win.ShowDialog() == true) LoadOrders();
        }

        private void EditBtn_Click(object sender, RoutedEventArgs e)
        {
            var row = SelectedOrder();
            if (row == null) return;

            var win = new OrderWindow(OrderWindowMode.Edit, row.OrderId, null) { Owner = this };
            if (win.ShowDialog() == true) LoadOrders();
        }

        private void DeleteBtn_Click(object sender, RoutedEventArgs e)
        {
            var row = SelectedOrder();
            if (row == null) return;

            var answer = MessageBox.Show(
                "Удалить заказ № " + row.OrderId + " (" + row.ClientFio + ", " + row.DateText + ")?\n" +
                "Товар из заказа вернётся на склад.",
                "Подтверждение удаления", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes) return;

            try
            {
                Db.DeleteOrder(row.OrderId);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось удалить заказ:\n" + ex.Message, "Чудо Обувь",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
            LoadOrders();
        }
    }
}

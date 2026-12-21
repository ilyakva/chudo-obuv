using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media.Imaging;

namespace ChudoObuv
{
    /// <summary>Роли. Значения совпадают с UserRole.RoleId в базе.</summary>
    public enum AppRole { Guest = 0, Admin = 1, Manager = 2, Client = 3 }

    public enum OrderWindowMode { Create, View, Edit }

    /// <summary>Недостаточно товара на складе (понятное пользователю сообщение).</summary>
    public class StockException : Exception
    {
        public StockException(string message) : base(message) { }
    }

    /// <summary>Форматирование чисел в рублях и размеров.</summary>
    public static class Fmt
    {
        public static readonly CultureInfo Ru = new CultureInfo("ru-RU");

        public static string Money(decimal value)
        {
            return value.ToString("N2", Ru) + " ₽";
        }

        public static string Size(decimal value)
        {
            return value.ToString("0.#", Ru);
        }
    }

    /// <summary>Текущий сеанс: пользователь, его права и корзина.</summary>
    public static class Session
    {
        public static AppUser User;
        public static List<OrderLine> Cart = new List<OrderLine>();

        public static AppRole Role
        {
            get { return User == null ? AppRole.Guest : User.Role; }
        }

        // Гость: только просмотр каталога без фильтров, сортировки и поиска
        public static bool CanFilter { get { return Role != AppRole.Guest; } }
        public static bool CanOrder { get { return Role != AppRole.Guest; } }
        // Менеджер и администратор: список заказов, состав, добавление и удаление
        public static bool CanViewOrders { get { return Role == AppRole.Admin || Role == AppRole.Manager; } }
        // Только администратор: редактирование заказа
        public static bool CanEditOrders { get { return Role == AppRole.Admin; } }

        public static void Logout()
        {
            User = null;
            Cart.Clear();
        }
    }

    public class AppUser
    {
        public int UserId { get; set; }
        public string Login { get; set; }
        public string LastName { get; set; }
        public string FirstName { get; set; }
        public string MiddleName { get; set; }
        public int RoleId { get; set; }
        public string RoleName { get; set; }

        public AppRole Role { get { return (AppRole)RoleId; } }

        public string FullName
        {
            get
            {
                return string.Join(" ", new[] { LastName, FirstName, MiddleName }
                    .Where(s => !string.IsNullOrWhiteSpace(s)));
            }
        }
    }

    /// <summary>Товарная позиция: модель + размер, с доступным количеством.</summary>
    public class StockSize
    {
        public int StockItemId { get; set; }
        public decimal SizeValue { get; set; }
        public int Quantity { get; set; }

        public string SizeText { get { return Fmt.Size(SizeValue); } }
    }

    /// <summary>Товар (модель) для каталога.</summary>
    public class ProductVm
    {
        private BitmapImage _image;

        public int ProductId { get; set; }
        public string Name { get; set; }
        public string Category { get; set; }
        public string Subcategory { get; set; }
        public string Manufacturer { get; set; }
        public string ImageFile { get; set; }
        public string Composition { get; set; }
        public string Description { get; set; }
        public decimal Price { get; set; }
        public int TotalQuantity { get; set; }
        public List<StockSize> Sizes { get; } = new List<StockSize>();

        public BitmapImage Image
        {
            get { return _image ?? (_image = ImageHelper.Load(ImageFile)); }
        }

        public string PriceText { get { return Fmt.Money(Price); } }
        public string CategoryText { get { return Category + " / " + Subcategory; } }
        public string ManufacturerText { get { return "Производитель: " + Manufacturer; } }
        public string CompositionText { get { return "Состав: " + Composition; } }
        public string DescriptionText { get { return "Описание: " + Description; } }

        public string SizesText
        {
            get
            {
                string range = Sizes.Count == 0
                    ? "—"
                    : string.Join(", ", Sizes.Select(s => s.SizeText));
                var available = Sizes.Where(s => s.Quantity > 0).ToList();
                string inStock = available.Count == 0
                    ? "нет в наличии"
                    : string.Join(", ", available.Select(s => s.SizeText + " (" + s.Quantity + ")"));
                return "Размерный ряд: " + range + "\nДоступно для заказа, размер (шт.): " + inStock;
            }
        }

        public string QuantityText { get { return "Всего в наличии: " + TotalQuantity + " шт."; } }

        /// <summary>Доступное количество (суммарно по всем размерам) не больше трёх.</summary>
        public bool IsLowStock { get { return TotalQuantity <= 3; } }

        public Visibility OrderButtonVisibility
        {
            get { return Session.CanOrder && TotalQuantity > 0 ? Visibility.Visible : Visibility.Collapsed; }
        }

        public string SearchText
        {
            get { return string.Join(" ", Name, Category, Subcategory, Manufacturer, Composition, Description); }
        }
    }

    /// <summary>Строка заказа (товарная позиция + количество + цена за единицу).</summary>
    public class OrderLine : INotifyPropertyChanged
    {
        private int _quantity;

        public int StockItemId { get; set; }
        public int ProductId { get; set; }
        public string ProductName { get; set; }
        public decimal SizeValue { get; set; }
        public decimal UnitPrice { get; set; }

        /// <summary>Максимум, который можно заказать по этой позиции.</summary>
        public int MaxQty { get; set; }

        public int Quantity
        {
            get { return _quantity; }
            set
            {
                if (_quantity == value) return;
                _quantity = value;
                OnChanged(nameof(Quantity));
                OnChanged(nameof(Sum));
                OnChanged(nameof(SumText));
            }
        }

        public decimal Sum { get { return Quantity * UnitPrice; } }
        public string SumText { get { return Fmt.Money(Sum); } }
        public string PriceText { get { return Fmt.Money(UnitPrice); } }
        public string SizeText { get { return Fmt.Size(SizeValue); } }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnChanged(string name)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        /// <summary>Добавляет позицию; если такая модель и размер уже есть, увеличивает количество.</summary>
        public static void AddOrMerge(IList<OrderLine> lines, OrderLine add)
        {
            var existing = lines.FirstOrDefault(l => l.StockItemId == add.StockItemId);
            if (existing == null)
            {
                lines.Add(add);
            }
            else
            {
                existing.MaxQty = Math.Max(existing.MaxQty, add.MaxQty);
                existing.Quantity += add.Quantity;
            }
        }
    }

    /// <summary>Строка списка заказов.</summary>
    public class OrderRow
    {
        public int OrderId { get; set; }
        public DateTime OrderDate { get; set; }
        public string ClientLastName { get; set; }
        public string ClientFirstName { get; set; }
        public string ClientMiddleName { get; set; }
        public int ItemsCount { get; set; }
        public int TotalQuantity { get; set; }
        public decimal TotalAmount { get; set; }

        public string DateText { get { return OrderDate.ToString("dd.MM.yyyy"); } }
        public string TotalText { get { return Fmt.Money(TotalAmount); } }

        public string ClientFio
        {
            get
            {
                return string.Join(" ", new[] { ClientLastName, ClientFirstName, ClientMiddleName }
                    .Where(s => !string.IsNullOrWhiteSpace(s)));
            }
        }
    }

    /// <summary>Заказ целиком — для чтения и сохранения.</summary>
    public class OrderData
    {
        public int OrderId { get; set; }
        public DateTime OrderDate { get; set; }
        public string LastName { get; set; }
        public string FirstName { get; set; }
        public string MiddleName { get; set; }
        public List<OrderLine> Lines { get; set; } = new List<OrderLine>();
    }

    /// <summary>Загрузка картинок товаров из папки Images рядом с exe.</summary>
    public static class ImageHelper
    {
        private static readonly Dictionary<string, BitmapImage> Cache = new Dictionary<string, BitmapImage>();

        public static BitmapImage Load(string fileName)
        {
            string key = fileName ?? string.Empty;
            BitmapImage cached;
            if (Cache.TryGetValue(key, out cached)) return cached;

            // если у товара нет картинки или файл не найден — показываем заглушку picture.png
            BitmapImage img = TryLoad(fileName) ?? TryLoad("picture.png");
            Cache[key] = img;
            return img;
        }

        private static BitmapImage TryLoad(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName)) return null;
            try
            {
                string path = Path.Combine(AppContext.BaseDirectory, "Images", fileName);
                if (!File.Exists(path)) return null;

                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 300;
                bmp.UriSource = new Uri(path, UriKind.Absolute);
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch
            {
                return null;
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Data.SqlClient;

namespace ChudoObuv
{
    /// <summary>Доступ к базе данных MS SQL Server.</summary>
    public static class Db
    {
        private const string DefaultConnection =
            "Server=localhost;Database=ChudoObuv;Trusted_Connection=True;TrustServerCertificate=True;";

        private static readonly string ConnectionString = LoadConnectionString();

        /// <summary>Строка подключения берётся из connection.txt рядом с exe (первая строка без #).</summary>
        private static string LoadConnectionString()
        {
            try
            {
                string file = Path.Combine(AppContext.BaseDirectory, "connection.txt");
                if (File.Exists(file))
                {
                    foreach (string raw in File.ReadAllLines(file))
                    {
                        string line = raw.Trim();
                        if (line.Length > 0 && !line.StartsWith("#")) return line;
                    }
                }
            }
            catch
            {
                // если файл не прочитался, используем значение по умолчанию
            }
            return DefaultConnection;
        }

        private static SqlConnection Open()
        {
            var con = new SqlConnection(ConnectionString);
            con.Open();
            return con;
        }

        private static void SafeRollback(SqlTransaction tx)
        {
            try { tx.Rollback(); }
            catch { /* не затираем исходную ошибку */ }
        }

        private static object ToDb(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? (object)DBNull.Value : value.Trim();
        }

        // ------------------------------------------------------------------ пользователи

        /// <summary>Поиск пользователя по логину (пароль не требуется). Если не найден — null.</summary>
        public static AppUser FindUser(string login)
        {
            const string sql =
                "SELECT u.UserId, u.Login, u.LastName, u.FirstName, u.MiddleName, u.RoleId, r.Name " +
                "FROM dbo.AppUser u JOIN dbo.UserRole r ON r.RoleId = u.RoleId " +
                "WHERE u.Login = @login";

            using (var con = Open())
            using (var cmd = new SqlCommand(sql, con))
            {
                cmd.Parameters.AddWithValue("@login", login);
                using (var rd = cmd.ExecuteReader())
                {
                    if (!rd.Read()) return null;
                    return new AppUser
                    {
                        UserId = rd.GetInt32(0),
                        Login = rd.GetString(1),
                        LastName = rd.GetString(2),
                        FirstName = rd.GetString(3),
                        MiddleName = rd.IsDBNull(4) ? null : rd.GetString(4),
                        RoleId = rd.GetInt32(5),
                        RoleName = rd.GetString(6)
                    };
                }
            }
        }

        // ------------------------------------------------------------------ каталог

        /// <summary>Все товары с суммарным количеством и списком товарных позиций (размеров).</summary>
        public static List<ProductVm> LoadProducts()
        {
            var list = new List<ProductVm>();

            using (var con = Open())
            {
                const string sqlProducts =
                    "SELECT ProductId, Name, Category, Subcategory, Manufacturer, ImageFile, " +
                    "Composition, Description, Price, TotalQuantity " +
                    "FROM dbo.vw_ProductCatalog ORDER BY Name";

                using (var cmd = new SqlCommand(sqlProducts, con))
                using (var rd = cmd.ExecuteReader())
                {
                    while (rd.Read())
                    {
                        list.Add(new ProductVm
                        {
                            ProductId = rd.GetInt32(0),
                            Name = rd.GetString(1),
                            Category = rd.GetString(2),
                            Subcategory = rd.GetString(3),
                            Manufacturer = rd.GetString(4),
                            ImageFile = rd.IsDBNull(5) ? null : rd.GetString(5),
                            Composition = rd.GetString(6),
                            Description = rd.GetString(7),
                            Price = rd.GetDecimal(8),
                            TotalQuantity = rd.GetInt32(9)
                        });
                    }
                }

                var byId = list.ToDictionary(p => p.ProductId);

                const string sqlStock =
                    "SELECT si.StockItemId, si.ProductId, sz.SizeValue, si.Quantity " +
                    "FROM dbo.StockItem si JOIN dbo.ShoeSize sz ON sz.SizeId = si.SizeId " +
                    "ORDER BY si.ProductId, sz.SizeValue";

                using (var cmd = new SqlCommand(sqlStock, con))
                using (var rd = cmd.ExecuteReader())
                {
                    while (rd.Read())
                    {
                        ProductVm p;
                        if (byId.TryGetValue(rd.GetInt32(1), out p))
                        {
                            p.Sizes.Add(new StockSize
                            {
                                StockItemId = rd.GetInt32(0),
                                SizeValue = rd.GetDecimal(2),
                                Quantity = rd.GetInt32(3)
                            });
                        }
                    }
                }
            }

            return list;
        }

        // ------------------------------------------------------------------ заказы

        public static List<OrderRow> LoadOrders()
        {
            const string sql =
                "SELECT OrderId, OrderDate, ClientLastName, ClientFirstName, ClientMiddleName, " +
                "ItemsCount, TotalQuantity, TotalAmount " +
                "FROM dbo.vw_OrderSummary ORDER BY OrderDate DESC, OrderId DESC";

            var list = new List<OrderRow>();
            using (var con = Open())
            using (var cmd = new SqlCommand(sql, con))
            using (var rd = cmd.ExecuteReader())
            {
                while (rd.Read())
                {
                    list.Add(new OrderRow
                    {
                        OrderId = rd.GetInt32(0),
                        OrderDate = rd.GetDateTime(1),
                        ClientLastName = rd.GetString(2),
                        ClientFirstName = rd.GetString(3),
                        ClientMiddleName = rd.IsDBNull(4) ? null : rd.GetString(4),
                        ItemsCount = rd.GetInt32(5),
                        TotalQuantity = rd.GetInt32(6),
                        TotalAmount = rd.GetDecimal(7)
                    });
                }
            }
            return list;
        }

        /// <summary>Заказ с составом. У строк MaxQty = остаток на складе + уже заказанное количество.</summary>
        public static OrderData LoadOrder(int orderId)
        {
            var order = new OrderData();

            using (var con = Open())
            {
                const string sqlHead =
                    "SELECT OrderId, OrderDate, ClientLastName, ClientFirstName, ClientMiddleName " +
                    "FROM dbo.Orders WHERE OrderId = @id";

                using (var cmd = new SqlCommand(sqlHead, con))
                {
                    cmd.Parameters.AddWithValue("@id", orderId);
                    using (var rd = cmd.ExecuteReader())
                    {
                        if (!rd.Read()) throw new InvalidOperationException("Заказ не найден (возможно, уже удалён).");
                        order.OrderId = rd.GetInt32(0);
                        order.OrderDate = rd.GetDateTime(1);
                        order.LastName = rd.GetString(2);
                        order.FirstName = rd.GetString(3);
                        order.MiddleName = rd.IsDBNull(4) ? null : rd.GetString(4);
                    }
                }

                const string sqlLines =
                    "SELECT oi.StockItemId, p.ProductId, p.Name, sz.SizeValue, oi.Quantity, oi.UnitPrice, si.Quantity " +
                    "FROM dbo.OrderItem oi " +
                    "JOIN dbo.StockItem si ON si.StockItemId = oi.StockItemId " +
                    "JOIN dbo.Product p ON p.ProductId = si.ProductId " +
                    "JOIN dbo.ShoeSize sz ON sz.SizeId = si.SizeId " +
                    "WHERE oi.OrderId = @id ORDER BY p.Name, sz.SizeValue";

                using (var cmd = new SqlCommand(sqlLines, con))
                {
                    cmd.Parameters.AddWithValue("@id", orderId);
                    using (var rd = cmd.ExecuteReader())
                    {
                        while (rd.Read())
                        {
                            int qty = rd.GetInt32(4);
                            order.Lines.Add(new OrderLine
                            {
                                StockItemId = rd.GetInt32(0),
                                ProductId = rd.GetInt32(1),
                                ProductName = rd.GetString(2),
                                SizeValue = rd.GetDecimal(3),
                                Quantity = qty,
                                UnitPrice = rd.GetDecimal(5),
                                MaxQty = rd.GetInt32(6) + qty
                            });
                        }
                    }
                }
            }

            return order;
        }

        /// <summary>Создаёт заказ и списывает товар со склада (одной транзакцией). Возвращает номер заказа.</summary>
        public static int CreateOrder(OrderData order)
        {
            using (var con = Open())
            using (var tx = con.BeginTransaction())
            {
                try
                {
                    int id;
                    const string sql =
                        "INSERT INTO dbo.Orders (OrderDate, ClientLastName, ClientFirstName, ClientMiddleName) " +
                        "OUTPUT INSERTED.OrderId VALUES (@d, @l, @f, @m)";

                    using (var cmd = new SqlCommand(sql, con, tx))
                    {
                        cmd.Parameters.AddWithValue("@d", order.OrderDate.Date);
                        cmd.Parameters.AddWithValue("@l", order.LastName.Trim());
                        cmd.Parameters.AddWithValue("@f", order.FirstName.Trim());
                        cmd.Parameters.AddWithValue("@m", ToDb(order.MiddleName));
                        id = (int)cmd.ExecuteScalar();
                    }

                    InsertLines(con, tx, id, order.Lines);
                    tx.Commit();
                    return id;
                }
                catch
                {
                    SafeRollback(tx);
                    throw;
                }
            }
        }

        /// <summary>
        /// Изменяет заказ: возвращает на склад прежний состав, записывает новый
        /// и снова списывает товар. Всё одной транзакцией.
        /// </summary>
        public static void UpdateOrder(OrderData order)
        {
            using (var con = Open())
            using (var tx = con.BeginTransaction())
            {
                try
                {
                    RestoreStock(con, tx, order.OrderId);

                    using (var cmd = new SqlCommand("DELETE FROM dbo.OrderItem WHERE OrderId = @id", con, tx))
                    {
                        cmd.Parameters.AddWithValue("@id", order.OrderId);
                        cmd.ExecuteNonQuery();
                    }

                    const string sql =
                        "UPDATE dbo.Orders SET OrderDate = @d, ClientLastName = @l, " +
                        "ClientFirstName = @f, ClientMiddleName = @m WHERE OrderId = @id";

                    using (var cmd = new SqlCommand(sql, con, tx))
                    {
                        cmd.Parameters.AddWithValue("@d", order.OrderDate.Date);
                        cmd.Parameters.AddWithValue("@l", order.LastName.Trim());
                        cmd.Parameters.AddWithValue("@f", order.FirstName.Trim());
                        cmd.Parameters.AddWithValue("@m", ToDb(order.MiddleName));
                        cmd.Parameters.AddWithValue("@id", order.OrderId);
                        if (cmd.ExecuteNonQuery() == 0)
                            throw new StockException("Заказ не найден (возможно, его уже удалили).");
                    }

                    InsertLines(con, tx, order.OrderId, order.Lines);
                    tx.Commit();
                }
                catch
                {
                    SafeRollback(tx);
                    throw;
                }
            }
        }

        /// <summary>Удаляет заказ; товар из заказа возвращается на склад.</summary>
        public static void DeleteOrder(int orderId)
        {
            using (var con = Open())
            using (var tx = con.BeginTransaction())
            {
                try
                {
                    RestoreStock(con, tx, orderId);

                    using (var cmd = new SqlCommand("DELETE FROM dbo.OrderItem WHERE OrderId = @id", con, tx))
                    {
                        cmd.Parameters.AddWithValue("@id", orderId);
                        cmd.ExecuteNonQuery();
                    }
                    using (var cmd = new SqlCommand("DELETE FROM dbo.Orders WHERE OrderId = @id", con, tx))
                    {
                        cmd.Parameters.AddWithValue("@id", orderId);
                        cmd.ExecuteNonQuery();
                    }
                    tx.Commit();
                }
                catch
                {
                    SafeRollback(tx);
                    throw;
                }
            }
        }

        private static void RestoreStock(SqlConnection con, SqlTransaction tx, int orderId)
        {
            const string sql =
                "UPDATE si SET si.Quantity = si.Quantity + oi.Quantity " +
                "FROM dbo.StockItem si JOIN dbo.OrderItem oi ON oi.StockItemId = si.StockItemId " +
                "WHERE oi.OrderId = @id";

            using (var cmd = new SqlCommand(sql, con, tx))
            {
                cmd.Parameters.AddWithValue("@id", orderId);
                cmd.ExecuteNonQuery();
            }
        }

        /// <summary>Списывает товар со склада и записывает строки заказа.</summary>
        private static void InsertLines(SqlConnection con, SqlTransaction tx, int orderId, List<OrderLine> lines)
        {
            const string sqlTake =
                "UPDATE dbo.StockItem SET Quantity = Quantity - @q " +
                "WHERE StockItemId = @s AND Quantity >= @q";
            const string sqlInsert =
                "INSERT INTO dbo.OrderItem (OrderId, StockItemId, Quantity, UnitPrice) " +
                "VALUES (@o, @s, @q, @p)";

            foreach (var line in lines)
            {
                using (var cmd = new SqlCommand(sqlTake, con, tx))
                {
                    cmd.Parameters.AddWithValue("@q", line.Quantity);
                    cmd.Parameters.AddWithValue("@s", line.StockItemId);
                    if (cmd.ExecuteNonQuery() == 0)
                    {
                        throw new StockException("Недостаточно товара на складе: «" + line.ProductName +
                                                 "», размер " + line.SizeText + ". Обновите список и уменьшите количество.");
                    }
                }

                using (var cmd = new SqlCommand(sqlInsert, con, tx))
                {
                    cmd.Parameters.AddWithValue("@o", orderId);
                    cmd.Parameters.AddWithValue("@s", line.StockItemId);
                    cmd.Parameters.AddWithValue("@q", line.Quantity);
                    cmd.Parameters.AddWithValue("@p", line.UnitPrice);
                    cmd.ExecuteNonQuery();
                }
            }
        }
    }
}

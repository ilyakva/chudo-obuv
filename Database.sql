/* =====================================================================
   «Чудо Обувь» — схема базы данных (Microsoft SQL Server)
   Скрипт можно запускать повторно: таблицы пересоздаются.
   Один скрипт: создаёт базу ChudoObuv, таблицы, представления и загружает данные
   ===================================================================== */

IF DB_ID(N'ChudoObuv') IS NULL
    CREATE DATABASE ChudoObuv COLLATE Cyrillic_General_CI_AS;
GO

USE ChudoObuv;
GO

/* ---------- удаление старых объектов (в порядке зависимостей) ---------- */
IF OBJECT_ID(N'dbo.vw_OrderSummary',   N'V') IS NOT NULL DROP VIEW  dbo.vw_OrderSummary;
IF OBJECT_ID(N'dbo.vw_ProductCatalog', N'V') IS NOT NULL DROP VIEW  dbo.vw_ProductCatalog;
IF OBJECT_ID(N'dbo.OrderItem',   N'U') IS NOT NULL DROP TABLE dbo.OrderItem;
IF OBJECT_ID(N'dbo.Orders',      N'U') IS NOT NULL DROP TABLE dbo.Orders;
IF OBJECT_ID(N'dbo.StockItem',   N'U') IS NOT NULL DROP TABLE dbo.StockItem;
IF OBJECT_ID(N'dbo.ShoeSize',    N'U') IS NOT NULL DROP TABLE dbo.ShoeSize;
IF OBJECT_ID(N'dbo.Product',     N'U') IS NOT NULL DROP TABLE dbo.Product;
IF OBJECT_ID(N'dbo.Manufacturer',N'U') IS NOT NULL DROP TABLE dbo.Manufacturer;
IF OBJECT_ID(N'dbo.Subcategory', N'U') IS NOT NULL DROP TABLE dbo.Subcategory;
IF OBJECT_ID(N'dbo.Category',    N'U') IS NOT NULL DROP TABLE dbo.Category;
IF OBJECT_ID(N'dbo.AppUser',     N'U') IS NOT NULL DROP TABLE dbo.AppUser;
IF OBJECT_ID(N'dbo.UserRole',    N'U') IS NOT NULL DROP TABLE dbo.UserRole;
GO

/* ---------- пользователи ---------- */
CREATE TABLE dbo.UserRole (
    RoleId  INT           NOT NULL CONSTRAINT PK_UserRole PRIMARY KEY,
    Name    NVARCHAR(50)  NOT NULL CONSTRAINT UQ_UserRole_Name UNIQUE
);

CREATE TABLE dbo.AppUser (
    UserId      INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_AppUser PRIMARY KEY,
    Login       NVARCHAR(50)  NOT NULL CONSTRAINT UQ_AppUser_Login UNIQUE,
    LastName    NVARCHAR(50)  NOT NULL,
    FirstName   NVARCHAR(50)  NOT NULL,
    MiddleName  NVARCHAR(50)  NULL,
    RoleId      INT           NOT NULL
        CONSTRAINT FK_AppUser_UserRole REFERENCES dbo.UserRole(RoleId)
);

/* ---------- справочники товаров ---------- */
CREATE TABLE dbo.Category (
    CategoryId  INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Category PRIMARY KEY,
    Name        NVARCHAR(50) NOT NULL CONSTRAINT UQ_Category_Name UNIQUE
);

CREATE TABLE dbo.Subcategory (
    SubcategoryId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Subcategory PRIMARY KEY,
    CategoryId    INT          NOT NULL
        CONSTRAINT FK_Subcategory_Category REFERENCES dbo.Category(CategoryId),
    Name          NVARCHAR(50) NOT NULL,
    CONSTRAINT UQ_Subcategory UNIQUE (CategoryId, Name)
);

CREATE TABLE dbo.Manufacturer (
    ManufacturerId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Manufacturer PRIMARY KEY,
    Name           NVARCHAR(100) NOT NULL CONSTRAINT UQ_Manufacturer_Name UNIQUE
);

/* Товар (модель обуви) */
CREATE TABLE dbo.Product (
    ProductId      INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Product PRIMARY KEY,
    Name           NVARCHAR(200)  NOT NULL,
    SubcategoryId  INT            NOT NULL
        CONSTRAINT FK_Product_Subcategory REFERENCES dbo.Subcategory(SubcategoryId),
    ManufacturerId INT            NOT NULL
        CONSTRAINT FK_Product_Manufacturer REFERENCES dbo.Manufacturer(ManufacturerId),
    ImageFile      NVARCHAR(100)  NULL,            -- имя файла в папке Images
    Composition    NVARCHAR(500)  NOT NULL,        -- состав
    Description    NVARCHAR(1000) NOT NULL,        -- описание
    Price          DECIMAL(10,2)  NOT NULL CONSTRAINT CK_Product_Price CHECK (Price > 0),
    CONSTRAINT UQ_Product_Name_Manufacturer UNIQUE (Name, ManufacturerId)
);

/* Размерный ряд */
CREATE TABLE dbo.ShoeSize (
    SizeId     INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ShoeSize PRIMARY KEY,
    SizeValue  DECIMAL(3,1) NOT NULL CONSTRAINT UQ_ShoeSize_Value UNIQUE
);

/* Товарная позиция = модель + размер; Quantity — доступное для заказа количество */
CREATE TABLE dbo.StockItem (
    StockItemId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_StockItem PRIMARY KEY,
    ProductId   INT NOT NULL
        CONSTRAINT FK_StockItem_Product REFERENCES dbo.Product(ProductId),
    SizeId      INT NOT NULL
        CONSTRAINT FK_StockItem_ShoeSize REFERENCES dbo.ShoeSize(SizeId),
    Quantity    INT NOT NULL CONSTRAINT CK_StockItem_Quantity CHECK (Quantity >= 0),
    CONSTRAINT UQ_StockItem UNIQUE (ProductId, SizeId)
);

/* ---------- заказы ---------- */
CREATE TABLE dbo.Orders (
    OrderId          INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Orders PRIMARY KEY,
    OrderDate        DATE          NOT NULL,
    ClientLastName   NVARCHAR(50)  NOT NULL,
    ClientFirstName  NVARCHAR(50)  NOT NULL,
    ClientMiddleName NVARCHAR(50)  NULL
);

CREATE TABLE dbo.OrderItem (
    OrderItemId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_OrderItem PRIMARY KEY,
    OrderId     INT NOT NULL
        CONSTRAINT FK_OrderItem_Orders REFERENCES dbo.Orders(OrderId) ON DELETE CASCADE,
    StockItemId INT NOT NULL
        CONSTRAINT FK_OrderItem_StockItem REFERENCES dbo.StockItem(StockItemId),
    Quantity    INT NOT NULL CONSTRAINT CK_OrderItem_Quantity CHECK (Quantity > 0),
    UnitPrice   DECIMAL(10,2) NOT NULL CONSTRAINT CK_OrderItem_UnitPrice CHECK (UnitPrice >= 0),
    CONSTRAINT UQ_OrderItem UNIQUE (OrderId, StockItemId)
);
GO

CREATE INDEX IX_Product_Subcategory ON dbo.Product(SubcategoryId);
CREATE INDEX IX_OrderItem_StockItem ON dbo.OrderItem(StockItemId);
CREATE INDEX IX_Orders_OrderDate    ON dbo.Orders(OrderDate);
GO

/* ---------- представления для приложения ---------- */

/* Каталог: товар + суммарное доступное количество по всем размерам */
CREATE VIEW dbo.vw_ProductCatalog
AS
SELECT  p.ProductId,
        p.Name,
        c.Name  AS Category,
        sc.Name AS Subcategory,
        m.Name  AS Manufacturer,
        p.ImageFile,
        p.Composition,
        p.Description,
        p.Price,
        ISNULL(SUM(si.Quantity), 0) AS TotalQuantity
FROM    dbo.Product p
        JOIN dbo.Subcategory  sc ON sc.SubcategoryId  = p.SubcategoryId
        JOIN dbo.Category     c  ON c.CategoryId      = sc.CategoryId
        JOIN dbo.Manufacturer m  ON m.ManufacturerId  = p.ManufacturerId
        LEFT JOIN dbo.StockItem si ON si.ProductId    = p.ProductId
GROUP BY p.ProductId, p.Name, c.Name, sc.Name, m.Name,
         p.ImageFile, p.Composition, p.Description, p.Price;
GO

/* Заказы: ключевая информация + итоговая сумма */
CREATE VIEW dbo.vw_OrderSummary
AS
SELECT  o.OrderId,
        o.OrderDate,
        o.ClientLastName,
        o.ClientFirstName,
        o.ClientMiddleName,
        COUNT(oi.OrderItemId)                   AS ItemsCount,
        ISNULL(SUM(oi.Quantity), 0)             AS TotalQuantity,
        ISNULL(SUM(oi.Quantity * oi.UnitPrice), 0) AS TotalAmount
FROM    dbo.Orders o
        LEFT JOIN dbo.OrderItem oi ON oi.OrderId = o.OrderId
GROUP BY o.OrderId, o.OrderDate, o.ClientLastName, o.ClientFirstName, o.ClientMiddleName;
GO

/* ---------- начальные данные (из файлов *_import.xlsx) ---------- */
INSERT INTO dbo.UserRole (RoleId, Name) VALUES
    (1, N'Администратор'),
    (2, N'Менеджер'),
    (3, N'Авторизованный пользователь');
GO

SET IDENTITY_INSERT dbo.AppUser ON;
INSERT INTO dbo.AppUser (UserId, Login, LastName, FirstName, MiddleName, RoleId) VALUES
    (1, N'isivanov', N'Иванов', N'Иван', N'Сергеевич', 1),
    (2, N'papetrov', N'Петров', N'Пётр', N'Алексеевич', 2),
    (3, N'asidorova', N'Сидорова', N'Анна', N'Дмитриевна', 3),
    (4, N'ekuznetsova', N'Кузнецова', N'Екатерина', N'Андреевна', 2),
    (5, N'dsmirnov', N'Смирнов', N'Дмитрий', N'Владимирович', 3),
    (6, N'apopov', N'Попов', N'Алексей', N'Николаевич', 1),
    (7, N'ovasileva', N'Васильева', N'Ольга', N'Игоревна', 3),
    (8, N'psokolov', N'Соколов', N'Павел', N'Викторович', 2),
    (9, N'tmikhailova', N'Михайлова', N'Татьяна', N'Юрьевна', 3),
    (10, N'nnovikova', N'Новикова', N'Наталья', N'Сергеевна', 2),
    (11, N'afedorov', N'Фёдоров', N'Андрей', N'Максимович', 1),
    (12, N'smorozov', N'Морозов', N'Сергей', N'Павлович', 3),
    (13, N'jvolkova', N'Волкова', N'Юлия', N'Александровна', 2),
    (14, N'aalekseev', N'Алексеев', N'Артём', N'Евгеньевич', 3),
    (15, N'ilebedeva', N'Лебедева', N'Ирина', N'Владимировна', 3),
    (16, N'negorov', N'Егоров', N'Никита', N'Денисович', 2),
    (17, N'epavlova', N'Павлова', N'Елена', N'Петровна', 3),
    (18, N'rkozlov', N'Козлов', N'Роман', N'Олегович', 1),
    (19, N'vstepanova', N'Степанова', N'Виктория', N'Романовна', 2),
    (20, N'vnikolaev', N'Николаев', N'Владимир', N'Иванович', 3);
SET IDENTITY_INSERT dbo.AppUser OFF;
GO

SET IDENTITY_INSERT dbo.Category ON;
INSERT INTO dbo.Category (CategoryId, Name) VALUES
    (1, N'Детская обувь'),
    (2, N'Женская обувь'),
    (3, N'Мужская обувь');
SET IDENTITY_INSERT dbo.Category OFF;
GO

SET IDENTITY_INSERT dbo.Subcategory ON;
INSERT INTO dbo.Subcategory (SubcategoryId, CategoryId, Name) VALUES
    (1, 1, N'Кроссовки'),
    (2, 1, N'Сапоги'),
    (3, 1, N'Босоножки'),
    (4, 1, N'Туфли'),
    (5, 2, N'Сапоги'),
    (6, 2, N'Босоножки'),
    (7, 2, N'Туфли'),
    (8, 2, N'Кроссовки'),
    (9, 3, N'Кроссовки'),
    (10, 3, N'Туфли'),
    (11, 3, N'Ботинки');
SET IDENTITY_INSERT dbo.Subcategory OFF;
GO

SET IDENTITY_INSERT dbo.Manufacturer ON;
INSERT INTO dbo.Manufacturer (ManufacturerId, Name) VALUES
    (1, N'Малыш-Спорт'),
    (2, N'Топ-Топ'),
    (3, N'Лапушка'),
    (4, N'Тёплые ножки'),
    (5, N'Северята'),
    (6, N'Весна'),
    (7, N'Здоровый шаг'),
    (8, N'Карапуз'),
    (9, N'Маленький франт'),
    (10, N'Барбари'),
    (11, N'Твой комфорт'),
    (12, N'Стиль и комфорт'),
    (13, N'Кожевенные традиции'),
    (14, N'Модный силуэт'),
    (15, N'Азимут'),
    (16, N'Берестов');
SET IDENTITY_INSERT dbo.Manufacturer OFF;
GO

SET IDENTITY_INSERT dbo.Product ON;
INSERT INTO dbo.Product (ProductId, Name, SubcategoryId, ManufacturerId, ImageFile, Composition, Description, Price) VALUES
    (1, N'Кроссовки детские «Звёздочка» экокожа', 1, 1, N'IMG_KS_195217.png', N'Верх — экокожа (полиуретан на хлопковой основе), подкладка — хлопок 100%, подошва — ПВХ', N'Кроссовки детские «Звёздочка» экокожа. Производитель: ООО «Малыш-Спорт», г. Смоленск', 2190.00),
    (2, N'Кроссовки детские «Гонщик» экокожа', 1, 2, N'IMG_KS_195213.png', N'Верх — экокожа (микрофибра), подкладка — текстиль сетчатый (полиэстер), подошва — термопластичная резина (ТЭП)', N'Кроссовки детские «Гонщик» экокожа. Производитель: Фабрика «Топ-Топ», г. Киров', 2490.00),
    (3, N'Кроссовки детские «Радуга» экокожа перфорированная', 1, 3, N'IMG_KS_195222.png', N'Верх — экокожа перфорированная, вставки — нейлон, стелька — ортопедическая с латексной подушкой, подошва — ЭВА', N'Кроссовки детские «Радуга» экокожа перфорированная. Производитель: ИП Смирнова Л.В. (бренд «Лапушка»), г. Вологда', 1990.00),
    (4, N'Сапожки детские «Снежинка» зимние на меху', 2, 4, N'IMG_KB_185501.png', N'Верх — экокожа морозостойкая, утеплитель — искусственный мех (акрил 70%, полиэстер 30%), подкладка — флис, подошва — термоэластопласт (ТЭП)', N'Сапожки детские «Снежинка» зимние на меху. Производитель: ООО «Тёплые ножки», г. Новосибирск', 3490.00),
    (5, N'Сапожки детские «Медвежонок» демисезонные непромокаемые', 2, 5, N'IMG_KB_164816.png', N'Верх — плащёвая ткань с водоотталкивающей пропиткой (полиэстер 100%), отделка — экокожа, подкладка — микрофибра, мембрана — AirTex, подошва — резина', N'Сапожки детские «Медвежонок» демисезонные непромокаемые. Производитель: Компания «Северята», г. Архангельск', 3190.00),
    (6, N'Сапожки детские «Принцесса» кожаные', 2, 6, N'IMG_KB_164811.png', N'Верх — натуральная кожа (КРС), подкладка — шерсть натуральная (70%), байка (30%), стелька — войлочная, подошва — полиуретан', N'Сапожки детские «Принцесса» кожаные. Производитель: Мастерская «Весна», г. Тула', 4290.00),
    (7, N'Сандалии детские «Пчёлка» ортопедические летние', 3, 7, N'IMG_KSd_195207.png', N'Верх — нубук натуральный, подкладка — кожа растительного дубления, стелька — анатомическая с супинатором (латекс + пробка), подошва — каучук', N'Сандалии детские «Пчёлка» ортопедические летние. Производитель: ООО «Здоровый шаг», г. Воронеж', 2790.00),
    (8, N'Сандалии детские «Морячок» текстильные с фиксатором', 3, 8, N'IMG_KSd_185508.png', N'Верх — джинсовая ткань (хлопок 100%), окантовка — искусственная кожа, подкладка — хлопок, подошва — ЭВА лёгкая', N'Сандалии детские «Морячок» текстильные с фиксатором. Производитель: ИП Кузнецов А.Д. (бренд «Карапуз»), г. Краснодар', 1690.00),
    (9, N'Туфли детские «Бантик» лаковые праздничные', 4, 9, N'IMG_KSho_185512.png', N'Верх — искусственная лаковая кожа (ПВХ), носок усиленный — термопластичный полиуретан, подкладка — кожа искусственная дышащая, стелька — анатомическая с амортизацией, подошва — полиуретан', N'Туфли детские «Бантик» лаковые праздничные. Производитель: Дом обуви «Маленький франт», г. Москва', 2390.00),
    (10, N'Сапоги зимние натуральная кожа', 5, 10, N'IMG_WB_170905.png', N'Верх — натуральная кожа, подкладка — евромех, натуральный мех, текстильный утеплитель, подошва — резина', N'Сапоги женские зимние, нескользящая, устойчивая подошва, натуральный мех. Производитель: Дом обуви «Барбари», г. Новороссийск', 25000.00),
    (11, N'Сапоги осенние натуральная кожа', 5, 10, N'IMG_WB_170859.png', N'Верх — натуральная кожа, подкладка — текстильный утеплитель, стелька — текстиль, подошва — ТПР', N'Сапоги женские демисезонные из высококачественной натуральной кожи. Производитель: Дом обуви «Барбари», г. Новороссийск', 15000.00),
    (12, N'Сапоги трубы демисезонные замшевые', 5, 11, N'IMG_WB_170906.png', N'Верх — натуральная замша, утепленные, тракторная подошва, стелька — байка, подошва — резина', N'Сапоги женские демисезонные замшевые. Производитель: ОАО «Твой комфорт», г. Ярославль', 17000.00),
    (13, N'Босоножки «Песчаный берег» коричневые', 6, 12, N'IMG_WSd_174332.png', N'Верх — 100% козья кожа, подкладка — 100% кожа; подошва: 100% кожа', N'Коричневая кожаная модель с открытым носком, боковой пряжкой и закрытым каблуком. Производитель: ИП «Стиль и комфорт», г. Санкт-Петербург', 7500.00),
    (14, N'Женские босоножки «Черный кофе» со скульптурным каблуком', 6, 13, N'IMG_WSd_185156.png', N'Верх — кожа собственного производств, подкладка — кожа; подошва: резина', N'Открытый носок и ремешок со сборной пряжкой, низкий каблук и резиновая подошва гарантируют комфорт. Производитель: ЗАО «Кожевенные традиции», г. Вятка', 5600.00),
    (15, N'Босоножки женские «Летний бриз»', 6, 14, N'IMG_WSd_185551.png', N'Верх — натуральная кожа, подкладка — натуральная кожа, подошва — кожа', N'Босоножки женские кожаные белые, регулируемый ремешок, закрытый каблук и кожаная подошва. Производитель: ООО «Модный силуэт», г. Кострома', 7130.00),
    (16, N'Демисезонные туфли натуральная кожа', 7, 14, N'IMG_WSho_174409.png', N'Верх — натуральная овечья кожа, подкладка и стелька — натуральная овечья кожа, подошва — резина', N'Комфортные лаконичные лодочки, классический дизайна с современными акцентами. Производитель: ООО «Модный силуэт», г. Кострома', 12340.00),
    (17, N'Туфли женские натуральная кожа с металлическими вставками', 7, 13, N'IMG_WSho_185202.png', N'Верх — натуральная телячьей кожа, металлическая пряжка, подкладка и стелька— натуральная овечья кожа, подошва — резина', N'Стильные туфли для весеннего и летнего сезона. Производитель: ЗАО «Кожевенные традиции», г. Вятка', 7757.00),
    (18, N'Туфли классические лодочки натуральная кожа', 7, 12, N'IMG_WSho_185545.png', N'Верх — натуральная кожа, подкладка и стелька — натуральная кожа, подошва — тунит', N'Модель из натуральной кожи, классический острый носок и изящная шпилька. Производитель: ИП «Стиль и комфорт», г. Санкт-Петербург', 7550.00),
    (19, N'Кроссовки белые с оранжевым и красным', 8, 2, N'IMG_WS_174110.png', N'Верх — 70% кожа, 30% текстиль, подкладка — текстиль, подошва — резина', N'Многослойный верх из кожи и текстиля. Производитель: Фабрика «Топ-Топ», г. Киров', 9450.00),
    (20, N'Кроссовки летние кожаные', 8, 2, N'IMG_WS_185528.png', N'Верх — 87% кожа, 11% текстиль, 2% синтетика; подкладка: 100% текстиль; подошва: резина, пластик', N'Уверенность на каждом шагу. Материал обеспечивает долговечность и комфорт при носке. Производитель: Фабрика «Топ-Топ», г. Киров', 8565.00),
    (21, N'Кроссовки кожаные', 8, 12, N'IMG_WS_185535.png', N'Верх — натуральная кожа, подкладка — кожа, подошва — полиуретан', N'Кроссовки женские из натуральной кожи. Производитель: ИП «Стиль и комфорт», г. Санкт-Петербург', 8765.00),
    (22, N'Кроссовки «Стиль и комфорт»', 8, 12, N'IMG_WS_185538.png', N'Верх — 70% кожа, 20% полиамид, 10% полиуретан; подкладка — текстиль, подошва — ТПУ', N'Кроссовки женские из натуральной кожи и синтетических материалов, сетчатые вставки. Производитель: ИП «Стиль и комфорт», г. Санкт-Петербург', 7795.00),
    (23, N'Кроссовки для бега «Драйв»', 9, 15, N'IMG_MS_185531.png', N'Верх — сетка, подкладка — текстиль, подошва — резина', N'Сочетание стиля, комфорта и современных технологий. Производитель: Фабрика «Азимут», г. Санкт-Петербург', 6550.00),
    (24, N'Кроссовки «Азимут Бег»', 9, 15, N'IMG_MS_185532.png', N'Верх — 6% кожа, 29% текстиль, 15% полимерные материалы; подкладка — 100% текстиль; подошва — полимерные материалы, резина', N'Универсальный выбор для повседневного использования. Производитель: Фабрика «Азимут», г. Санкт-Петербург', 7890.00),
    (25, N'Кроссовки', 9, 2, N'IMG_MS_185533.png', N'Верх — 56% кожа, 29% текстиль, 15% полимерные материалы; подкладка — 100% текстиль; подошва — полимерные материалы, резина', N'Кроссовки для мужчин, идеальное сочетание стиля и комфорта. Производитель: Фабрика «Топ-Топ», г. Киров', 9567.00),
    (26, N'Черные туфли в классическом стиле — база для деловых образов', 10, 10, N'IMG_MSho_190514.png', N'Верх — натуральная кожа, подкладка — текстиль, стелька — натуральная кожа, подошва — резина', N'Модель выполнена из натуральной кожи, на резиновой подошве. Производитель: Дом обуви «Барбари», г. Новороссийск', 24569.00),
    (27, N'Туфли мужские светлые классика демисезонные', 10, 16, N'IMG_MSho_190518.png', N'Верх — натуральная кожа, подкладка — текстиль, стелька — натуральная кожа, подошва — ТЭП', N'Туфли на низком каблуке кожаные', 10155.00),
    (28, N'Туфли из натуральной кожи', 10, 16, N'IMG_MSho_191612.png', N'Верх — натуральная кожа, подкладка — натуральная кожа, стелька — натуральная кожа, подошва — резина', N'Модель выполнена из натуральной кожи, на резиновой подошве, поддеживает классический и деловой стиль образов. Производитель: Дом обуви «Берестов», г. Москва', 25625.00),
    (29, N'Ботинки мужские демисезонные', 11, 10, N'IMG_MB_174349.png', N'Верх — натуральная кожа, подкладка — текстиль, подошва — искусственный материал', N'Ботинки из натуральной кожи темно-коричневого и черного цвета на шнурках. Производитель: Дом обуви «Берестов», г. Москва', 21500.00),
    (30, N'Ботинки черные из натуральной кожи', 11, 13, N'IMG_MB_191200.png', N'Верх — натуральная кожа, подкладка — ворсин, стелька — ворсин, подошва — тунит', N'Ботинки представляют баланс традиций и современности. Выполнены из натуральной кожи насыщенного черного цвета. Производитель: ЗАО «Кожевенные традиции», г. Вятка', 14567.00),
    (31, N'Ботинки зимние классические', 11, 10, N'IMG_MB_191205.png', N'Верх — натуральная кожа, подкладка — натуральный мех, стелька — натуральный мех, подошва — ТЭП', N'Выбор на каждый день — натуральная кожа, натуральный мех. Производитель: Дом обуви «Барбари», г. Новороссийск', 15670.00);
SET IDENTITY_INSERT dbo.Product OFF;
GO

SET IDENTITY_INSERT dbo.ShoeSize ON;
INSERT INTO dbo.ShoeSize (SizeId, SizeValue) VALUES
    (1, 18),
    (2, 19),
    (3, 20),
    (4, 21),
    (5, 22),
    (6, 23),
    (7, 24),
    (8, 25),
    (9, 26),
    (10, 27),
    (11, 28),
    (12, 29),
    (13, 30),
    (14, 31),
    (15, 32),
    (16, 33),
    (17, 34),
    (18, 35),
    (19, 36),
    (20, 36.5),
    (21, 37),
    (22, 37.5),
    (23, 38),
    (24, 38.5),
    (25, 39),
    (26, 39.5),
    (27, 40),
    (28, 40.5),
    (29, 41),
    (30, 41.5),
    (31, 42),
    (32, 42.5),
    (33, 43),
    (34, 44),
    (35, 45);
SET IDENTITY_INSERT dbo.ShoeSize OFF;
GO

SET IDENTITY_INSERT dbo.StockItem ON;
INSERT INTO dbo.StockItem (StockItemId, ProductId, SizeId, Quantity) VALUES
    (1, 1, 3, 20),
    (2, 1, 4, 20),
    (3, 1, 5, 20),
    (4, 1, 6, 20),
    (5, 1, 7, 20),
    (6, 1, 8, 20),
    (7, 2, 16, 2),
    (8, 2, 17, 2),
    (9, 3, 2, 30),
    (10, 3, 3, 30),
    (11, 4, 2, 15),
    (12, 4, 3, 15),
    (13, 5, 4, 5),
    (14, 5, 5, 5),
    (15, 5, 6, 5),
    (16, 6, 1, 4),
    (17, 6, 2, 4),
    (18, 6, 3, 4),
    (19, 7, 4, 4),
    (20, 7, 5, 4),
    (21, 7, 6, 4),
    (22, 7, 7, 4),
    (23, 8, 10, 7),
    (24, 8, 11, 7),
    (25, 8, 12, 7),
    (26, 8, 13, 7),
    (27, 9, 1, 7),
    (28, 9, 2, 7),
    (29, 9, 3, 7),
    (30, 10, 19, 12),
    (31, 10, 21, 12),
    (32, 11, 25, 2),
    (33, 11, 27, 2),
    (34, 12, 21, 5),
    (35, 12, 25, 5),
    (36, 12, 27, 5),
    (37, 13, 19, 10),
    (38, 13, 21, 10),
    (39, 13, 23, 10),
    (40, 13, 25, 10),
    (41, 13, 27, 10),
    (42, 14, 18, 3),
    (43, 15, 21, 23),
    (44, 15, 25, 23),
    (45, 15, 27, 23),
    (46, 16, 19, 25),
    (47, 16, 21, 25),
    (48, 16, 23, 25),
    (49, 17, 19, 4),
    (50, 17, 23, 4),
    (51, 17, 25, 4),
    (52, 17, 27, 4),
    (53, 18, 18, 9),
    (54, 18, 23, 9),
    (55, 19, 18, 2),
    (56, 19, 19, 2),
    (57, 20, 21, 5),
    (58, 20, 22, 5),
    (59, 20, 23, 5),
    (60, 20, 24, 5),
    (61, 21, 18, 16),
    (62, 21, 19, 16),
    (63, 21, 23, 16),
    (64, 21, 25, 16),
    (65, 22, 18, 3),
    (66, 22, 23, 3),
    (67, 23, 30, 18),
    (68, 23, 31, 18),
    (69, 23, 32, 18),
    (70, 23, 33, 18),
    (71, 24, 23, 50),
    (72, 24, 24, 50),
    (73, 24, 25, 50),
    (74, 24, 26, 50),
    (75, 24, 27, 50),
    (76, 24, 29, 50),
    (77, 25, 29, 3),
    (78, 25, 31, 3),
    (79, 25, 34, 3),
    (80, 26, 27, 23),
    (81, 26, 29, 23),
    (82, 26, 33, 23),
    (83, 27, 31, 15),
    (84, 27, 33, 15),
    (85, 27, 34, 15),
    (86, 28, 34, 3),
    (87, 29, 29, 1),
    (88, 29, 31, 1),
    (89, 30, 31, 20),
    (90, 30, 33, 20),
    (91, 31, 29, 30),
    (92, 31, 31, 30);
SET IDENTITY_INSERT dbo.StockItem OFF;
GO

SET IDENTITY_INSERT dbo.Orders ON;
INSERT INTO dbo.Orders (OrderId, OrderDate, ClientLastName, ClientFirstName, ClientMiddleName) VALUES
    (1, '2026-04-02', N'Сидорова', N'Анна', N'Дмитриевна'),
    (2, '2026-04-05', N'Павлова', N'Елена', N'Петровна'),
    (3, '2026-04-08', N'Васильева', N'Ольга', N'Игоревна'),
    (4, '2026-04-12', N'Лебедева', N'Ирина', N'Владимировна'),
    (5, '2026-04-18', N'Морозов', N'Сергей', N'Павлович'),
    (6, '2026-04-22', N'Михайлова', N'Татьяна', N'Юрьевна'),
    (7, '2026-04-25', N'Алексеев', N'Артём', N'Евгеньевич'),
    (8, '2026-04-28', N'Николаев', N'Владимир', N'Иванович'),
    (9, '2026-05-05', N'Смирнов', N'Дмитрий', N'Владимирович'),
    (10, '2026-05-08', N'Павлова', N'Елена', N'Петровна');
SET IDENTITY_INSERT dbo.Orders OFF;
GO

INSERT INTO dbo.OrderItem (OrderId, StockItemId, Quantity, UnitPrice) VALUES
    (1, 1, 1, 2190.00),
    (1, 20, 1, 2790.00),
    (2, 30, 1, 25000.00),
    (2, 39, 1, 7500.00),
    (3, 34, 1, 17000.00),
    (3, 57, 1, 8565.00),
    (3, 65, 1, 7795.00),
    (4, 50, 1, 7757.00),
    (4, 48, 1, 12340.00),
    (4, 44, 1, 7130.00),
    (4, 62, 1, 8765.00),
    (4, 32, 1, 15000.00),
    (5, 77, 1, 9567.00),
    (5, 87, 1, 21500.00),
    (5, 73, 1, 7890.00),
    (6, 80, 1, 24569.00),
    (6, 89, 1, 14567.00),
    (6, 91, 1, 15670.00),
    (7, 16, 1, 4290.00),
    (7, 2, 2, 2190.00),
    (7, 24, 1, 1690.00),
    (8, 86, 1, 25625.00),
    (8, 75, 3, 7890.00),
    (8, 70, 2, 6550.00),
    (9, 7, 1, 2490.00),
    (9, 14, 2, 3190.00),
    (10, 53, 1, 7550.00),
    (10, 43, 1, 7130.00),
    (10, 46, 1, 12340.00),
    (10, 61, 2, 8765.00);
GO

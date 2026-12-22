using Microsoft.EntityFrameworkCore;
using StoreManager.Core.Data;

namespace StoreManager.Core.Services;

/// <summary>Erro de regra com mensagem para mostrar ao usuário.</summary>
public sealed class StoreException(string message) : Exception(message);

/// <summary>
/// Tudo o que o app faz no banco local: produtos, vendas, despesas, usuários e resumo.
/// Cada método abre e fecha seu próprio contexto (simples e sem estado preso).
/// </summary>
public sealed class StoreService(string dbPath, string photosFolder)
{
    public string DbPath { get; } = dbPath;
    public string PhotosFolder { get; } = photosFolder;

    /// <summary>Algo foi gravado (produto, preço, venda, configuração...). Vem na thread de quem gravou.</summary>
    public event Action? Changed;

    private StoreDb Db()
    {
        var db = StoreDb.Open(DbPath);
        db.SavedChanges += (_, _) => Changed?.Invoke();
        return db;
    }

    public void Initialize()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(DbPath))!);
        Directory.CreateDirectory(PhotosFolder);
        using var db = Db();
        db.Database.Migrate();
    }

    // ---------- Configurações ----------

    public string GetSetting(string key, string fallback = "")
    {
        using var db = Db();
        return db.Settings.Find(key)?.Value ?? fallback;
    }

    public void SetSetting(string key, string value)
    {
        using var db = Db();
        var s = db.Settings.Find(key);
        if (s is null) db.Settings.Add(new Setting { Key = key, Value = value });
        else s.Value = value;
        db.SaveChanges();
    }

    public string StoreName
    {
        get => GetSetting("store.name", "Minha Loja");
        set => SetSetting("store.name", value.Trim());
    }

    // ---------- Usuários ----------

    public bool HasUsers()
    {
        using var db = Db();
        return db.Users.Any();
    }

    public User? Login(string username, string password)
    {
        using var db = Db();
        var user = db.Users.FirstOrDefault(u => u.Username == username.Trim().ToLower() && u.Active);
        return user is not null && Passwords.Verify(password, user.PasswordHash) ? user : null;
    }

    public List<User> GetUsers()
    {
        using var db = Db();
        return db.Users.OrderBy(u => u.Name).ToList();
    }

    public User SaveUser(int? id, string name, string username, string? password, bool isAdmin, bool active)
    {
        name = name.Trim();
        username = username.Trim().ToLower();
        if (name.Length < 2) throw new StoreException("Digite o nome da pessoa.");
        if (username.Length < 3 || username.Contains(' ')) throw new StoreException("O usuário precisa ter pelo menos 3 letras e nenhum espaço.");
        using var db = Db();
        if (db.Users.Any(u => u.Username == username && u.Id != id)) throw new StoreException("Já existe alguém com esse usuário.");
        var user = id is null ? new User() : db.Users.Find(id) ?? throw new StoreException("Usuário não encontrado.");
        if (id is null)
        {
            if (string.IsNullOrEmpty(password)) throw new StoreException("Crie uma senha.");
            db.Users.Add(user);
        }
        if (!string.IsNullOrEmpty(password))
        {
            if (password.Length < 4) throw new StoreException("A senha precisa ter pelo menos 4 caracteres.");
            user.PasswordHash = Passwords.Hash(password);
        }
        user.Name = name;
        user.Username = username;
        user.IsAdmin = isAdmin;
        user.Active = active;
        if (!db.Users.Any(u => u.IsAdmin && u.Active && u.Id != user.Id) && (!isAdmin || !active))
            throw new StoreException("Precisa ficar pelo menos um administrador ativo.");
        db.SaveChanges();
        return user;
    }

    public void ResetPassword(string username, string newPassword)
    {
        if (newPassword.Length < 4) throw new StoreException("A senha precisa ter pelo menos 4 caracteres.");
        using var db = Db();
        var user = db.Users.FirstOrDefault(u => u.Username == username.Trim().ToLower() && u.Active)
                   ?? throw new StoreException("Não achei esse usuário.");
        user.PasswordHash = Passwords.Hash(newPassword);
        db.SaveChanges();
    }

    // ---------- Cardápio ----------

    public List<Category> GetCategories()
    {
        using var db = Db();
        return db.Categories.OrderBy(c => c.SortOrder).ThenBy(c => c.Name).ToList();
    }

    public Category SaveCategory(int? id, string name)
    {
        name = name.Trim();
        if (name.Length == 0) throw new StoreException("Digite o nome da categoria.");
        using var db = Db();
        var c = id is null ? new Category { SortOrder = db.Categories.Count() } : db.Categories.Find(id)!;
        if (id is null) db.Categories.Add(c);
        c.Name = name;
        db.SaveChanges();
        return c;
    }

    public void DeleteCategory(int id)
    {
        using var db = Db();
        if (db.Categories.Find(id) is { } c)
        {
            db.Categories.Remove(c);
            db.SaveChanges();
        }
    }

    public List<Product> GetProducts(bool includeInactive = false)
    {
        using var db = Db();
        return db.Products.Include(p => p.Category)
            .Where(p => includeInactive || p.Active)
            .AsEnumerable()
            .OrderByDescending(p => p.Popular).ThenBy(p => p.Category?.SortOrder).ThenBy(p => p.Name)
            .ToList();
    }

    /// <summary>Salva o produto. <paramref name="newPhotoPath"/> é uma imagem escolhida pelo usuário (copiada para a pasta do app).</summary>
    public Product SaveProduct(int? id, string name, string? description, decimal price, int? categoryId,
        bool popular, bool active, string? newPhotoPath, bool removePhoto = false, string? optionsJson = null, bool keepOptions = true)
    {
        name = name.Trim();
        if (name.Length == 0) throw new StoreException("Digite o nome do produto.");
        if (price < 0) throw new StoreException("O preço não pode ser negativo.");
        using var db = Db();
        var p = id is null ? new Product() : db.Products.Find(id) ?? throw new StoreException("Produto não encontrado.");
        if (id is null) db.Products.Add(p);
        p.Name = name;
        p.Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        p.Price = Math.Round(price, 2);
        p.CategoryId = categoryId;
        p.Popular = popular;
        p.Active = active;
        if (!keepOptions || optionsJson is not null) p.OptionsJson = optionsJson;
        if (removePhoto) p.PhotoFile = null;
        if (!string.IsNullOrEmpty(newPhotoPath))
        {
            if (!File.Exists(newPhotoPath)) throw new StoreException("Não achei a imagem escolhida.");
            var file = $"{Guid.NewGuid():N}{Path.GetExtension(newPhotoPath).ToLowerInvariant()}";
            File.Copy(newPhotoPath, Path.Combine(PhotosFolder, file));
            p.PhotoFile = file;
        }
        db.SaveChanges();
        return p;
    }

    public string? PhotoPath(Product p) =>
        p.PhotoFile is null ? null : Path.Combine(PhotosFolder, p.PhotoFile) is var path && File.Exists(path) ? path : null;

    // ---------- Vendas ----------

    /// <summary>Salva a venda (nova ou já aberta). Se <paramref name="payment"/> vier, ela fica paga.</summary>
    public Sale SaveSale(int? id, OrderType type, string? customerName, IEnumerable<(int? ProductId, string Name, decimal UnitPrice, int Quantity)> items,
        decimal discount, string? userName, PaymentMethod? payment = null, decimal amountReceived = 0,
        int? customerId = null, string? paymentProvider = null, string? paymentReference = null) =>
        SaveSale(id, type, customerName, items.Select(i => new SaleLine(i.ProductId, i.Name, i.UnitPrice, i.Quantity)), discount, userName,
            payment, amountReceived, customerId, paymentProvider, paymentReference);

    /// <param name="onceKey">Configuração gravada como "1" junto com a venda, tudo ou nada. Se ela já existe, a venda já foi feita.</param>
    public Sale SaveSale(int? id, OrderType type, string? customerName, IEnumerable<SaleLine> items,
        decimal discount, string? userName, PaymentMethod? payment = null, decimal amountReceived = 0,
        int? customerId = null, string? paymentProvider = null, string? paymentReference = null, int? tabNumber = null, string? onceKey = null)
    {
        var lines = items.Where(i => i.Quantity > 0).ToList();
        if (lines.Count == 0) throw new StoreException("O pedido está vazio. Toque em um produto para adicionar.");
        using var db = Db();
        if (onceKey is not null)
        {
            if (db.Settings.Find(onceKey) is not null) throw new StoreException("Esse pedido já foi aceito.");
            db.Settings.Add(new Setting { Key = onceKey, Value = "1" });
        }
        Sale sale;
        if (id is null)
        {
            var today = DateOnly.FromDateTime(DateTime.Now);
            var number = (db.Sales.Where(s => s.BusinessDate == today).Max(s => (int?)s.Number) ?? 0) + 1;
            if (tabNumber is { } t && db.Sales.Any(s => s.Status == SaleStatus.Aberta && s.TabNumber == t))
                throw new StoreException($"A comanda {t} já está aberta.");
            sale = new Sale { BusinessDate = today, Number = number, UserName = userName, TabNumber = tabNumber };
            db.Sales.Add(sale);
        }
        else
        {
            sale = db.Sales.Include(s => s.Items).FirstOrDefault(s => s.Id == id) ?? throw new StoreException("Pedido não encontrado.");
            if (sale.Status != SaleStatus.Aberta) throw new StoreException("Este pedido já foi fechado.");
            if (tabNumber is { } t && sale.TabNumber != t)
            {
                if (db.Sales.Any(s => s.Id != sale.Id && s.Status == SaleStatus.Aberta && s.TabNumber == t))
                    throw new StoreException($"A comanda {t} já está aberta.");
                sale.TabNumber = t;
            }
            db.SaleItems.RemoveRange(sale.Items);
            sale.Items.Clear();
        }
        sale.Type = type;
        sale.CustomerName = string.IsNullOrWhiteSpace(customerName) ? null : customerName.Trim();
        sale.CustomerId = null;
        if (customerId is { } cid)
        {
            var customer = db.Customers.Find(cid) ?? throw new StoreException("Cliente não encontrado.");
            sale.CustomerId = cid;
            sale.CustomerName ??= customer.Name;
        }
        foreach (var l in lines)
            sale.Items.Add(new SaleItem
            {
                ProductId = l.ProductId, ProductName = l.Name, UnitPrice = l.UnitPrice, Quantity = l.Quantity,
                Options = string.IsNullOrWhiteSpace(l.Options) ? null : l.Options, Notes = string.IsNullOrWhiteSpace(l.Notes) ? null : l.Notes.Trim()
            });
        sale.Discount = Math.Max(0, Math.Round(discount, 2));
        sale.Recalculate();

        if (payment is { } method)
        {
            if (method == PaymentMethod.Dinheiro && amountReceived < sale.Total)
                throw new StoreException($"O valor recebido é menor que o total ({sale.Total:C}).");
            sale.PaymentMethod = method;
            sale.AmountReceived = method == PaymentMethod.Dinheiro ? amountReceived : sale.Total;
            sale.Change = sale.AmountReceived - sale.Total;
            sale.Status = SaleStatus.Paga;
            sale.PaidAt = DateTime.Now;
            sale.PaymentProvider = paymentProvider;
            sale.PaymentReference = paymentReference;
        }
        db.SaveChanges();
        return sale;
    }

    /// <summary>Pedido aberto da comanda, se houver.</summary>
    public Sale? FindOpenTab(int number)
    {
        using var db = Db();
        return db.Sales.Include(s => s.Items).FirstOrDefault(s => s.Status == SaleStatus.Aberta && s.TabNumber == number);
    }

    /// <summary>
    /// Lança itens na comanda: se ela já está aberta, soma aos itens que já estavam; senão abre a comanda.
    /// </summary>
    public Sale AddToTab(int number, IEnumerable<SaleLine> items, OrderType type, string? customerName, string? userName, int? customerId = null,
        decimal discount = 0)
    {
        if (number <= 0) throw new StoreException("Digite o número da comanda (ex.: 12).");
        var open = FindOpenTab(number);
        if (open is null)
            return SaveSale(null, type, customerName, items, discount, userName, customerId: customerId, tabNumber: number);
        var merged = open.Items.Select(i => new SaleLine(i.ProductId, i.ProductName, i.UnitPrice, i.Quantity, i.Options, i.Notes)).ToList();
        foreach (var line in items)
        {
            var same = merged.FindIndex(m => m.ProductId == line.ProductId && m.Name == line.Name && m.UnitPrice == line.UnitPrice
                                             && (m.Options ?? "") == (line.Options ?? "") && (m.Notes ?? "") == (line.Notes ?? ""));
            if (same >= 0) merged[same] = merged[same] with { Quantity = merged[same].Quantity + line.Quantity };
            else merged.Add(line);
        }
        return SaveSale(open.Id, open.Type, string.IsNullOrWhiteSpace(customerName) ? open.CustomerName : customerName, merged,
            open.Discount + Math.Max(0, discount), userName, customerId: customerId ?? open.CustomerId);
    }

    public List<Sale> GetOpenSales()
    {
        using var db = Db();
        return db.Sales.Include(s => s.Items).Where(s => s.Status == SaleStatus.Aberta)
            .OrderBy(s => s.CreatedAt).ToList();
    }

    public List<Sale> GetSales(DateOnly from, DateOnly to)
    {
        using var db = Db();
        return db.Sales.Include(s => s.Items)
            .Where(s => s.BusinessDate >= from && s.BusinessDate <= to && s.Status != SaleStatus.Aberta)
            .OrderByDescending(s => s.CreatedAt).ToList();
    }

    /// <summary>Pagos que a cozinha ainda não terminou, os mais antigos primeiro (inclusive de outros dias).</summary>
    public List<Sale> GetInProgress()
    {
        using var db = Db();
        return db.Sales.Include(s => s.Items).Where(s => s.Status == SaleStatus.Paga && s.DoneAt == null)
            .OrderBy(s => s.PaidAt).ToList();
    }

    /// <summary>Marca como pronto (ou desfaz, com <paramref name="done"/> falso).</summary>
    public void CompleteSale(int id, bool done = true)
    {
        using var db = Db();
        var sale = db.Sales.Find(id) ?? throw new StoreException("Pedido não encontrado.");
        sale.DoneAt = done ? DateTime.Now : null;
        db.SaveChanges();
    }

    public int KitchenPrintCount(int id)
    {
        using var db = Db();
        return db.Sales.Where(s => s.Id == id).Select(s => s.KitchenPrints).FirstOrDefault();
    }

    /// <summary>Conta uma impressão do papel da cozinha. Devolve quantas já tinham saído antes.</summary>
    public int MarkKitchenPrinted(int id)
    {
        using var db = Db();
        var sale = db.Sales.Find(id) ?? throw new StoreException("Pedido não encontrado.");
        var before = sale.KitchenPrints;
        sale.KitchenPrints++;
        db.SaveChanges();
        return before;
    }

    public void CancelSale(int id)
    {
        using var db = Db();
        var sale = db.Sales.Find(id) ?? throw new StoreException("Pedido não encontrado.");
        sale.Status = SaleStatus.Cancelada;
        db.SaveChanges();
    }

    // ---------- Caixa ----------

    public CashSession? GetOpenCash()
    {
        using var db = Db();
        return db.CashSessions.Include(c => c.Movements).FirstOrDefault(c => c.ClosedAt == null);
    }

    public CashSession OpenCash(decimal openingAmount, string? userName)
    {
        if (openingAmount < 0) throw new StoreException("O troco inicial não pode ser negativo.");
        using var db = Db();
        if (db.CashSessions.Any(c => c.ClosedAt == null)) throw new StoreException("O caixa já está aberto.");
        var cash = new CashSession { OpeningAmount = Math.Round(openingAmount, 2), OpenedBy = userName };
        db.CashSessions.Add(cash);
        db.SaveChanges();
        return cash;
    }

    public CashMovement AddCashMovement(CashMovementKind kind, decimal amount, string reason, string? userName)
    {
        if (amount <= 0) throw new StoreException("Digite um valor maior que zero.");
        using var db = Db();
        var cash = db.CashSessions.FirstOrDefault(c => c.ClosedAt == null) ?? throw new StoreException("Abra o caixa primeiro.");
        if (kind == CashMovementKind.Sangria && amount > CashReport(cash).ExpectedCash)
            throw new StoreException("Não dá para tirar mais do que tem na gaveta.");
        var m = new CashMovement
        {
            CashSessionId = cash.Id, Kind = kind, Amount = Math.Round(amount, 2), UserName = userName,
            Reason = string.IsNullOrWhiteSpace(reason) ? (kind == CashMovementKind.Sangria ? "Retirada" : "Reforço de troco") : reason.Trim()
        };
        db.CashMovements.Add(m);
        db.SaveChanges();
        return m;
    }

    /// <summary>Números do turno: vendas por forma de pagamento e quanto deve ter na gaveta.</summary>
    public CashReportData CashReport(CashSession cash)
    {
        using var db = Db();
        var end = cash.ClosedAt ?? DateTime.MaxValue;
        var sales = db.Sales.Where(s => s.Status == SaleStatus.Paga && s.PaidAt >= cash.OpenedAt && s.PaidAt <= end).ToList();
        var movements = db.CashMovements.Where(m => m.CashSessionId == cash.Id).OrderBy(m => m.CreatedAt).ToList();
        decimal By(PaymentMethod m) => sales.Where(s => s.PaymentMethod == m).Sum(s => s.Total);
        var cashSales = By(PaymentMethod.Dinheiro);
        var supply = movements.Where(m => m.Kind == CashMovementKind.Suprimento).Sum(m => m.Amount);
        var withdraw = movements.Where(m => m.Kind == CashMovementKind.Sangria).Sum(m => m.Amount);
        return new CashReportData(cash.OpeningAmount, cashSales, By(PaymentMethod.Cartao), By(PaymentMethod.Pix),
            supply, withdraw, cash.OpeningAmount + cashSales + supply - withdraw, sales.Count, sales.Sum(s => s.Total), movements);
    }

    public CashSession CloseCash(decimal counted, string? notes, string? userName)
    {
        if (counted < 0) throw new StoreException("O valor contado não pode ser negativo.");
        using var db = Db();
        var cash = db.CashSessions.FirstOrDefault(c => c.ClosedAt == null) ?? throw new StoreException("O caixa já está fechado.");
        var report = CashReport(cash);
        cash.ClosedAt = DateTime.Now;
        cash.ClosedBy = userName;
        cash.ExpectedCash = report.ExpectedCash;
        cash.CountedCash = Math.Round(counted, 2);
        cash.SalesTotal = report.SalesTotal;
        cash.Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        db.SaveChanges();
        return cash;
    }

    public List<CashSession> GetClosedCash(int count = 30)
    {
        using var db = Db();
        return db.CashSessions.Where(c => c.ClosedAt != null).OrderByDescending(c => c.ClosedAt).Take(count).ToList();
    }

    // ---------- Clientes ----------

    public List<CustomerInfo> GetCustomers(string? search = null)
    {
        using var db = Db();
        var term = search?.Trim() ?? string.Empty;
        var customers = db.Customers.ToList()
            .Where(c => term.Length == 0
                        || c.Name.Contains(term, StringComparison.CurrentCultureIgnoreCase)
                        || (c.Phone ?? string.Empty).Contains(term))
            .ToList();
        var stats = db.Sales.Where(s => s.CustomerId != null && s.Status == SaleStatus.Paga)
            .Select(s => new { s.CustomerId, s.Total, s.CreatedAt })
            .AsEnumerable()
            .GroupBy(s => s.CustomerId!.Value)
            .ToDictionary(g => g.Key, g => (Count: g.Count(), Total: g.Sum(x => x.Total), Last: g.Max(x => x.CreatedAt)));
        return customers
            .Select(c => stats.TryGetValue(c.Id, out var st)
                ? new CustomerInfo(c, st.Count, st.Total, st.Last)
                : new CustomerInfo(c, 0, 0, null))
            .OrderByDescending(c => c.LastPurchase ?? DateTime.MinValue).ThenBy(c => c.Customer.Name)
            .ToList();
    }

    public Customer SaveCustomer(int? id, string name, string? phone, string? address, string? notes)
    {
        name = name.Trim();
        if (name.Length < 2) throw new StoreException("Digite o nome do cliente.");
        using var db = Db();
        var c = id is null ? new Customer() : db.Customers.Find(id) ?? throw new StoreException("Cliente não encontrado.");
        if (id is null) db.Customers.Add(c);
        c.Name = name;
        c.Phone = Clean(phone);
        c.Address = Clean(address);
        c.Notes = Clean(notes);
        db.SaveChanges();
        return c;
    }

    /// <summary>Apaga o cadastro. As vendas continuam, só perdem o vínculo.</summary>
    public void DeleteCustomer(int id)
    {
        using var db = Db();
        if (db.Customers.Find(id) is { } c)
        {
            foreach (var s in db.Sales.Where(s => s.CustomerId == id)) s.CustomerId = null;
            db.Customers.Remove(c);
            db.SaveChanges();
        }
    }

    /// <summary>Todas as vendas do cliente (abertas, pagas e canceladas), da mais nova para a mais velha.</summary>
    public List<Sale> GetCustomerSales(int customerId)
    {
        using var db = Db();
        return db.Sales.Include(s => s.Items).Where(s => s.CustomerId == customerId)
            .OrderByDescending(s => s.CreatedAt).ToList();
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    // ---------- Despesas ----------

    public static readonly string[] ExpenseCategories = ["Compras", "Aluguel", "Luz e água", "Salários", "Embalagens", "Outros"];

    public List<Expense> GetExpenses(DateOnly from, DateOnly to)
    {
        using var db = Db();
        return db.Expenses.Where(e => e.Date >= from && e.Date <= to).OrderByDescending(e => e.Date).ThenByDescending(e => e.Id).ToList();
    }

    public Expense AddExpense(DateOnly date, string description, string category, decimal amount)
    {
        if (string.IsNullOrWhiteSpace(description)) throw new StoreException("Escreva o que foi pago.");
        if (amount <= 0) throw new StoreException("Digite um valor maior que zero.");
        using var db = Db();
        var e = new Expense { Date = date, Description = description.Trim(), Category = category, Amount = Math.Round(amount, 2) };
        db.Expenses.Add(e);
        db.SaveChanges();
        return e;
    }

    public void DeleteExpense(int id)
    {
        using var db = Db();
        if (db.Expenses.Find(id) is { } e)
        {
            db.Expenses.Remove(e);
            db.SaveChanges();
        }
    }

    // ---------- Resumo ----------

    /// <summary>Vendas pagas do período; com horário, só as feitas entre <paramref name="fromHour"/> e <paramref name="toHour"/> (exclusivo).</summary>
    private List<Sale> PaidSales(DateOnly from, DateOnly to, int? fromHour, int? toHour) =>
        GetSales(from, to).Where(s => s.Status == SaleStatus.Paga && InHours(s, fromHour, toHour)).ToList();

    private static bool InHours(Sale s, int? fromHour, int? toHour)
    {
        var h = (s.PaidAt ?? s.CreatedAt).Hour;
        return (fromHour is null || h >= fromHour) && (toHour is null || h < toHour);
    }

    public PeriodSummary Summarize(DateOnly from, DateOnly to, int? fromHour = null, int? toHour = null)
    {
        var sales = PaidSales(from, to, fromHour, toHour);
        var expenses = GetExpenses(from, to);
        var revenue = sales.Sum(s => s.Total);
        var spent = expenses.Sum(e => e.Amount);
        return new PeriodSummary(
            from, to, revenue, sales.Count, sales.Count == 0 ? 0 : Math.Round(revenue / sales.Count, 2), spent, revenue - spent,
            sales.SelectMany(s => s.Items)
                .GroupBy(i => i.ProductName)
                .Select(g => new ProductTotal(g.Key, g.Sum(i => i.Quantity), g.Sum(i => i.Total)))
                .OrderByDescending(p => p.Quantity).ThenByDescending(p => p.Revenue).Take(10).ToList(),
            Enum.GetValues<PaymentMethod>()
                .Select(m => new MethodTotal(m, sales.Where(s => s.PaymentMethod == m).Sum(s => s.Total), sales.Count(s => s.PaymentMethod == m)))
                .ToList());
    }

    /// <summary>
    /// Faturamento em fatias para o gráfico: por hora quando o período é um dia só, senão por dia.
    /// A fatia N do período atual é comparada com a fatia N do anterior.
    /// </summary>
    public List<decimal> RevenueSeries(DateOnly from, DateOnly to, int? fromHour = null, int? toHour = null)
    {
        var sales = PaidSales(from, to, fromHour, toHour);
        if (from == to)
        {
            var hours = new decimal[24];
            foreach (var s in sales) hours[(s.PaidAt ?? s.CreatedAt).Hour] += s.Total;
            return [.. hours];
        }
        var days = new decimal[to.DayNumber - from.DayNumber + 1];
        foreach (var s in sales) days[s.BusinessDate.DayNumber - from.DayNumber] += s.Total;
        return [.. days];
    }

    /// <summary>Faturamento e despesas de cada um dos últimos meses (o atual por último).</summary>
    public List<MonthTotal> LastMonths(int count, DateOnly today)
    {
        var first = new DateOnly(today.Year, today.Month, 1).AddMonths(-(count - 1));
        var last = new DateOnly(today.Year, today.Month, 1).AddMonths(1).AddDays(-1);
        var sales = GetSales(first, last).Where(s => s.Status == SaleStatus.Paga).ToList();
        var expenses = GetExpenses(first, last);
        return Enumerable.Range(0, count).Select(i =>
        {
            var m = first.AddMonths(i);
            return new MonthTotal(m,
                sales.Where(s => s.BusinessDate.Year == m.Year && s.BusinessDate.Month == m.Month).Sum(s => s.Total),
                expenses.Where(e => e.Date.Year == m.Year && e.Date.Month == m.Month).Sum(e => e.Amount));
        }).ToList();
    }

    /// <summary>Período anterior do mesmo tamanho (ex.: hoje → ontem; estes 7 dias → os 7 antes).</summary>
    public static (DateOnly From, DateOnly To) PreviousPeriod(DateOnly from, DateOnly to)
    {
        var days = to.DayNumber - from.DayNumber + 1;
        return (from.AddDays(-days), from.AddDays(-1));
    }

    /// <summary>Variação em %: null quando não há base para comparar.</summary>
    public static decimal? PercentChange(decimal current, decimal previous) =>
        previous == 0 ? null : Math.Round((current - previous) / previous * 100, 1);
}

/// <summary>Uma linha do pedido: produto, preço já com as escolhas, quantidade, escolhas e observação.</summary>
public sealed record SaleLine(int? ProductId, string Name, decimal UnitPrice, int Quantity, string? Options = null, string? Notes = null);

public sealed record CashReportData(
    decimal Opening, decimal CashSales, decimal CardSales, decimal PixSales, decimal Supplies, decimal Withdrawals,
    decimal ExpectedCash, int SalesCount, decimal SalesTotal, List<CashMovement> Movements);
public sealed record CustomerInfo(Customer Customer, int Purchases, decimal Spent, DateTime? LastPurchase);
public sealed record MonthTotal(DateOnly Month, decimal Revenue, decimal Expenses);
public sealed record ProductTotal(string Name, int Quantity, decimal Revenue);
public sealed record MethodTotal(PaymentMethod Method, decimal Amount, int Count);

public sealed record PeriodSummary(
    DateOnly From, DateOnly To, decimal Revenue, int SalesCount, decimal AverageTicket,
    decimal Expenses, decimal Profit, List<ProductTotal> TopProducts, List<MethodTotal> ByMethod);

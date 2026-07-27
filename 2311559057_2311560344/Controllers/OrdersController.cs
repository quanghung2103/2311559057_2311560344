using Employee23BITV01.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace Employee23BITV01.Controllers
{
    public class OrdersController : Controller
    {
        private readonly AppDbContext _context;

        public OrdersController(AppDbContext context)
        {
            _context = context;
        }

        // ========== 1. ORDER DISPLAY + ADVANCED SEARCH ==========
        public async Task<IActionResult> Index(string searchCustomer, decimal? minPrice, decimal? maxPrice)
        {
            var query = _context.Orders
                .Include(o => o.OrderDetails)
                .AsQueryable();

            // Search by Customer Name
            if (!string.IsNullOrEmpty(searchCustomer))
            {
                query = query.Where(o => o.CustomerName.Contains(searchCustomer));
            }

            // Filter by Total Amount range
            if (minPrice.HasValue)
            {
                query = query.Where(o => o.TotalAmount >= minPrice.Value);
            }
            if (maxPrice.HasValue)
            {
                query = query.Where(o => o.TotalAmount <= maxPrice.Value);
            }

            var orders = await query
                .Select(o => new OrderViewModel
                {
                    Id = o.Id,
                    CustomerName = o.CustomerName,
                    OrderDate = o.OrderDate,
                    TotalAmount = o.TotalAmount,
                    DistinctProductCount = o.OrderDetails.Count
                })
                .ToListAsync();

            ViewBag.SearchCustomer = searchCustomer;
            ViewBag.MinPrice = minPrice;
            ViewBag.MaxPrice = maxPrice;

            return View(orders);
        }

        // ========== 2. CREATE ORDER (GET) ==========
        public async Task<IActionResult> Create()
        {
            ViewBag.Products = new SelectList(await _context.Products.ToListAsync(), "Id", "Name");
            return View();
        }

        // ========== 3. CREATE ORDER (POST) - TRANSACTION ==========
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(OrderCreateViewModel model)
        {
            if (!ModelState.IsValid)
            {
                ViewBag.Products = new SelectList(await _context.Products.ToListAsync(), "Id", "Name");
                return View(model);
            }

            // Bắt đầu Transaction
            using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                // 1. Lấy thông tin sản phẩm
                var product = await _context.Products.FindAsync(model.ProductId);
                if (product == null)
                {
                    ModelState.AddModelError("", "Sản phẩm không tồn tại.");
                    ViewBag.Products = new SelectList(await _context.Products.ToListAsync(), "Id", "Name");
                    return View(model);
                }

                // 2. Kiểm tra StockQuantity
                if (model.Quantity > product.StockQuantity)
                {
                    ModelState.AddModelError("", $"Số lượng tồn kho không đủ. Chỉ còn {product.StockQuantity} sản phẩm.");
                    ViewBag.Products = new SelectList(await _context.Products.ToListAsync(), "Id", "Name");
                    return View(model);
                }

                // 3. Lấy UnitPrice từ Products
                decimal unitPrice = product.Price;

                // 4. Tạo Order
                var order = new Order
                {
                    CustomerName = model.CustomerName,
                    OrderDate = DateTime.Now,
                    TotalAmount = model.Quantity * unitPrice
                };

                _context.Orders.Add(order);
                await _context.SaveChangesAsync(); // Lấy được Order.Id

                // 5. Tạo OrderDetail
                var orderDetail = new OrderDetail
                {
                    OrderId = order.Id,
                    ProductId = model.ProductId,
                    Quantity = model.Quantity,
                    UnitPrice = unitPrice
                };

                _context.OrderDetails.Add(orderDetail);

                // 6. Trừ StockQuantity
                product.StockQuantity -= model.Quantity;
                _context.Products.Update(product);

                // 7. Lưu tất cả
                await _context.SaveChangesAsync();

                // 8. Commit transaction
                await transaction.CommitAsync();

                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                ModelState.AddModelError("", $"Lỗi: {ex.Message}");
                ViewBag.Products = new SelectList(await _context.Products.ToListAsync(), "Id", "Name");
                return View(model);
            }
        }

        // ========== 4. REVENUE STATISTICS (LINQ) ==========
        public async Task<IActionResult> Statistics()
        {
            // Tổng doanh thu
            var totalRevenue = await _context.Orders.SumAsync(o => o.TotalAmount);

            // Top 3 sản phẩm bán chạy (theo tổng Quantity)
            var topProducts = await _context.OrderDetails
                .GroupBy(od => new { od.ProductId, od.Product.Name })
                .Select(g => new TopProductViewModel
                {
                    ProductName = g.Key.Name,
                    TotalQuantitySold = g.Sum(od => od.Quantity)
                })
                .OrderByDescending(x => x.TotalQuantitySold)
                .Take(3)
                .ToListAsync();

            var vm = new StatisticsViewModel
            {
                TotalRevenue = totalRevenue,
                TopProducts = topProducts
            };

            return View(vm);
        }
    }

    // ========== VIEW MODELS ==========
    public class OrderViewModel
    {
        public int Id { get; set; }
        public string CustomerName { get; set; } = string.Empty;
        public DateTime OrderDate { get; set; }
        public decimal TotalAmount { get; set; }
        public int DistinctProductCount { get; set; }
    }

    public class OrderCreateViewModel
    {
        public string CustomerName { get; set; } = string.Empty;
        public int ProductId { get; set; }
        public int Quantity { get; set; }
    }

    public class TopProductViewModel
    {
        public string ProductName { get; set; } = string.Empty;
        public int TotalQuantitySold { get; set; }
    }

    public class StatisticsViewModel
    {
        public decimal TotalRevenue { get; set; }
        public List<TopProductViewModel> TopProducts { get; set; } = new();
    }
}
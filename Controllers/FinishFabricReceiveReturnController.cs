
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using ReportHub_V2.Data;
using ReportHub_V2.Models;
using ReportHub_V2.ViewModels;

namespace ReportHub_V2.Controllers
{
    public class FinishFabricReceiveReturnController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly ILogger<FinishFabricReceiveReturnController> _logger;

        public FinishFabricReceiveReturnController(
            ApplicationDbContext context,
            UserManager<ApplicationUser> userManager,
            ILogger<FinishFabricReceiveReturnController> logger)
        {
            _context = context;
            _userManager = userManager;
            _logger = logger;
        }

        // ==========================================
        // DTO CLASSES
        // ==========================================

        public class BatchDto
        {
            public string? BATCH_NO { get; set; }
        }

        public class AvailableRollDto
        {
            public string? BATCH_NO { get; set; }
            public string? COMPANY_NAME { get; set; }
            public string? STORE_NAME { get; set; }
            public decimal? PROD_ID { get; set; }
            public string? ITEM_DESCRIPTION { get; set; }
            public string? BARCODE_NO { get; set; }
            public double? AVAILABLE_QNTY { get; set; }
        }

        // ==========================================
        // LOAD BATCH DROPDOWN
        // ==========================================

        private async Task LoadBatchNo()
        {
            try
            {
                var batchList = await _context.Database
                    .SqlQueryRaw<BatchDto>(
                        "EXEC dbo.SP_GET_BATCH_NO")
                    .ToListAsync();

                var dropdownList = batchList
                    .Where(x => !string.IsNullOrWhiteSpace(x.BATCH_NO))
                    .Select(x => new SelectListItem
                    {
                        Value = x.BATCH_NO!.Trim(),
                        Text = x.BATCH_NO.Trim()
                    })
                    .ToList();

                ViewBag.BatchList = dropdownList;

                _logger.LogInformation(
                    "Batch dropdown loaded successfully. Total: {Count}",
                    dropdownList.Count);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error loading Batch Number dropdown.");

                ViewBag.BatchList = new List<SelectListItem>();
            }
        }


        // ==========================================
        // GET: AVAILABLE ROLLS
        // SP: GET_AVAILABLE_ROLLS
        // PARAMETER: BATCH NO
        // ==========================================



        [HttpGet]
        public async Task<IActionResult> GetAvailableRolls(string batchNo)
        {
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();

            try
            {
                if (string.IsNullOrWhiteSpace(batchNo))
                {
                    return BadRequest(new
                    {
                        message = "Batch No is required."
                    });
                }

                batchNo = batchNo.Trim();

                _context.Database.SetCommandTimeout(
                    TimeSpan.FromSeconds(120));

                // 1. LOAD AVAILABLE ROLLS FROM SP

                var data = await _context.Database
                    .SqlQueryRaw<AvailableRollDto>(
                        "EXEC dbo.GET_AVAILABLE_ROLLS @p_batch_no = {0}",
                        batchNo)
                    .ToListAsync();

                // 2. GET EXISTING RETURNED BARCODES

                var existingBarcodes = await _context.TblFinFabRcvRtn
                    .AsNoTracking()
                    .Where(x =>
                        x.BatchNo == batchNo &&
                        x.BarcodeNo != null)
                    .Select(x => x.BarcodeNo)
                    .ToListAsync();

                var existingBarcodeSet = new HashSet<string>(
                    existingBarcodes
                        .Where(x => !string.IsNullOrWhiteSpace(x))
                        .Select(x => x.Trim()),
                    StringComparer.OrdinalIgnoreCase);

                // 3. FILTER NEW BARCODES

                var filteredData = data
                    .Where(x =>
                        !string.IsNullOrWhiteSpace(x.BARCODE_NO) &&
                        !existingBarcodeSet.Contains(
                            x.BARCODE_NO.Trim()))
                    .ToList();

                // 4. COUNTS

                int totalRolls = data
                    .Where(x => !string.IsNullOrWhiteSpace(x.BARCODE_NO))
                    .Select(x => x.BARCODE_NO.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Count();

                int returnedCount = data
                    .Where(x =>
                        !string.IsNullOrWhiteSpace(x.BARCODE_NO) &&
                        existingBarcodeSet.Contains(x.BARCODE_NO.Trim()))
                    .Select(x => x.BARCODE_NO.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Count();

                int availableCount = filteredData
                    .Select(x => x.BARCODE_NO.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Count();

                stopwatch.Stop();

                // 5. RETURN RESPONSE

                return Json(new
                {
                    success = true,
                    batchNo = batchNo,
                    totalRolls = totalRolls,
                    returnedCount = returnedCount,
                    availableCount = availableCount,
                    allReturned = totalRolls > 0 && availableCount == 0,
                    data = filteredData
                });
            }
            catch (Exception ex)
            {
                stopwatch.Stop();

                _logger.LogError(
                    ex,
                    "Error loading available rolls for Batch: {BatchNo}",
                    batchNo);

                return StatusCode(500, new
                {
                    success = false,
                    message = "Unable to load available rolls."
                });
            }
        }



        [HttpGet]
        public async Task<IActionResult> Create()
        {
            await LoadBatchNo();

            return View(new FinishFabricReceiveReturnViewModel());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(
            FinishFabricReceiveReturnViewModel model)
        {
            try
            {
                // 1. VALIDATION
                if (model.BarcodeNos == null ||
                    !model.BarcodeNos.Any())
                {
                    ModelState.AddModelError(
                        nameof(model.BarcodeNos),
                        "Please select at least one Barcode.");
                }

                var selectedBarcodes = (model.BarcodeNos ?? new List<string>())
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => x.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                if (selectedBarcodes.Count == 0)
                {
                    ModelState.AddModelError(
                        nameof(model.BarcodeNos),
                        "Please select at least one valid Barcode.");
                }

                if (!ModelState.IsValid)
                {
                    await LoadBatchNo();
                    return View(model);
                }

                string batchNo = model.BatchNo!.Trim();
                string storeName = model.StoreName!.Trim();

                // 2. LOAD AVAILABLE ROLLS

                _context.Database.SetCommandTimeout(
                    TimeSpan.FromSeconds(120));

                var availableRolls = await _context.Database
                    .SqlQueryRaw<AvailableRollDto>(
                        "EXEC dbo.GET_AVAILABLE_ROLLS @p_batch_no = {0}",
                        batchNo)
                    .ToListAsync();


                // 3. VERIFY SELECTED BARCODES
                var recordsToSave = new List<TblFinFabRcvRtn>();

                var invalidBarcodes = new List<string>();

                foreach (var barcode in selectedBarcodes)
                {
                    var roll = availableRolls.FirstOrDefault(x =>

                        string.Equals(
                            x.BATCH_NO?.Trim(),
                            batchNo,
                            StringComparison.OrdinalIgnoreCase)

                        &&

                        string.Equals(
                            x.STORE_NAME?.Trim(),
                            storeName,
                            StringComparison.OrdinalIgnoreCase)

                        &&

                        string.Equals(
                            x.BARCODE_NO?.Trim(),
                            barcode,
                            StringComparison.OrdinalIgnoreCase)
                    );

                    if (roll == null)
                    {
                        invalidBarcodes.Add(barcode);
                        continue;
                    }

                    // =====================================
                    // 4. CREATE ENTITY RECORD
                    // =====================================

                    recordsToSave.Add(new TblFinFabRcvRtn
                    {
                        BatchNo = roll.BATCH_NO?.Trim(),
                        StoreName = roll.STORE_NAME?.Trim(),
                        CompanyName = roll.COMPANY_NAME,
                        ProdId = roll.PROD_ID,
                        ItemDescription = roll.ITEM_DESCRIPTION,
                        BarcodeNo = roll.BARCODE_NO,
                        AvailableQnty = roll.AVAILABLE_QNTY,
                        RrType = "Return",
                        CreatedAt = DateTime.Now,
                        CreatedBy = User.Identity?.Name
                    });
                }

                // =====================================
                // 5. CHECK INVALID BARCODE
                // =====================================

                if (invalidBarcodes.Any())
                {
                    ModelState.AddModelError(
                        string.Empty,
                        "Invalid or unavailable Data: " +
                        string.Join(", ", invalidBarcodes));

                    await LoadBatchNo();
                    return View(model);
                }

                // =====================================
                // 6. SAVE MULTIPLE RECORDS
                // =====================================

                await using var transaction =
                    await _context.Database.BeginTransactionAsync();

                await _context.TblFinFabRcvRtn.AddRangeAsync(recordsToSave);

                await _context.SaveChangesAsync();

                await transaction.CommitAsync();

                // =====================================
                // 7. SUCCESS
                // =====================================

                TempData["SuccessMessage"] =
                    $"{recordsToSave.Count} Data saved successfully!";

                return RedirectToAction(
                    nameof(FanishFabricReceiveReturnList));
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error saving multiple Fabric Receive Return records.");

                ModelState.AddModelError(
                    string.Empty,
                    "Unable to save records. Please try again.");

                await LoadBatchNo();

                return View(model);
            }
        }




        [HttpGet]
        public async Task<IActionResult> FanishFabricReceiveReturnList(
            int page = 1,
            string searchString = "")
        {
            const int pageSize = 20;

            if (page < 1)
                page = 1;

            var userId = User.FindFirst(
                System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;

            // =====================================
            // MENU & PERMISSIONS
            // =====================================

            var menuId = await _context.TblMenu
                .Where(x => x.MenuName == "Finish Fabric Receive Return")
                .Select(x => x.MenuId)
                .FirstOrDefaultAsync();

            var userPermissions = await (
                from up in _context.TblUserPermission
                join pa in _context.TblPermissionAction
                    on up.ActionId equals pa.ActionId
                where up.UserId == userId
                      && up.MenuId == menuId
                      && up.IsAllowed
                select pa.ActionName
            ).ToListAsync();

            ViewBag.CanView = userPermissions.Contains("View");
            ViewBag.CanCreate = userPermissions.Contains("Create");
            ViewBag.CanEdit = userPermissions.Contains("Edit");
            ViewBag.CanDelete = userPermissions.Contains("Delete");

            // =====================================
            // BASE QUERY
            // =====================================

            var query = _context.TblFinFabRcvRtn
                .AsNoTracking()
                .Where(x => x.RrType == "Return")
                .AsQueryable();

            // =====================================
            // SEARCH
            // =====================================

            if (!string.IsNullOrWhiteSpace(searchString))
            {
                searchString = searchString.Trim();

                query = query.Where(x =>
                    (x.BatchNo != null &&
                     x.BatchNo.Contains(searchString))
                    ||
                    (x.BarcodeNo != null &&
                     x.BarcodeNo.Contains(searchString))
                    ||
                    (x.CompanyName != null &&
                     x.CompanyName.Contains(searchString))
                    ||
                    (x.StoreName != null &&
                     x.StoreName.Contains(searchString))
                    ||
                    (x.ItemDescription != null &&
                     x.ItemDescription.Contains(searchString))
                );
            }

            // =====================================
            // TOTAL RECORDS
            // =====================================

            var totalRecords = await query.CountAsync();

            var totalPages = (int)Math.Ceiling(
                totalRecords / (double)pageSize);

            if (totalPages > 0 && page > totalPages)
                page = totalPages;

            // =====================================
            // PAGINATION
            // =====================================

            var records = await query
                .OrderByDescending(x => x.Ffrrid)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            // =====================================
            // VIEWBAG
            // =====================================

            ViewBag.CurrentPage = page;
            ViewBag.TotalPages = totalPages;
            ViewBag.totalReadings = totalRecords;
            ViewBag.SearchString = searchString;

            return View(records);
        }

        //Righ now Edit not needed

        //[HttpGet]
        //public async Task<IActionResult> Edit(int id)
        //{
        //    await LoadBatchNo();

        //    var data = await _context.TblFinFabRcvRtn
        //        .FirstOrDefaultAsync(x => x.Ffrrid == id);

        //    if (data == null)
        //    {
        //        return NotFound();
        //    }

        //    var model = new FinishFabricReceiveReturnViewModel
        //    {
        //        Frrid = data.Ffrrid,
        //        BatchNo = data.BatchNo,
        //        StoreName = data.StoreName,
        //        BarcodeNos = new List<string>
        //{
        //    data.BarcodeNo!
        //}
        //    };

        //    return View(model);
        //}
        //[HttpPost]
        //[ValidateAntiForgeryToken]
        //public async Task<IActionResult> Edit(int id,FinishFabricReceiveReturnViewModel model)
        //{
        //    try
        //    {
        //        // 1. VALIDATION

        //        if (model.BarcodeNos == null ||
        //            !model.BarcodeNos.Any())
        //        {
        //            ModelState.AddModelError(
        //                nameof(model.BarcodeNos),
        //                "Please select at least one Barcode.");
        //        }

        //        var selectedBarcodes = (model.BarcodeNos ?? new List<string>())
        //            .Where(x => !string.IsNullOrWhiteSpace(x))
        //            .Select(x => x.Trim())
        //            .Distinct(StringComparer.OrdinalIgnoreCase)
        //            .ToList();

        //        if (selectedBarcodes.Count == 0)
        //        {
        //            ModelState.AddModelError(
        //                nameof(model.BarcodeNos),
        //                "Please select at least one valid Barcode.");
        //        }

        //        if (!ModelState.IsValid)
        //        {
        //            await LoadBatchNo();
        //            return View(model);
        //        }

        //        // 2. LOAD EXISTING RECORD

        //        var existingData = await _context.TblFinFabRcvRtn
        //            .FirstOrDefaultAsync(x => x.Ffrrid == id);

        //        if (existingData == null)
        //        {
        //            return NotFound();
        //        }

        //        string batchNo = model.BatchNo!.Trim();
        //        string storeName = model.StoreName!.Trim();

        //        // 3. LOAD AVAILABLE ROLLS

        //        _context.Database.SetCommandTimeout(
        //            TimeSpan.FromSeconds(120));

        //        var availableRolls = await _context.Database
        //            .SqlQueryRaw<AvailableRollDto>(
        //                "EXEC dbo.GET_AVAILABLE_ROLLS @p_batch_no = {0}",
        //                batchNo)
        //            .ToListAsync();

        //        // 4. VERIFY SELECTED BARCODE

        //        var recordsToUpdate = new List<TblFinFabRcvRtn>();

        //        var invalidBarcodes = new List<string>();

        //        foreach (var barcode in selectedBarcodes)
        //        {
        //            var roll = availableRolls.FirstOrDefault(x =>

        //                string.Equals(
        //                    x.BATCH_NO?.Trim(),
        //                    batchNo,
        //                    StringComparison.OrdinalIgnoreCase)

        //                &&

        //                string.Equals(
        //                    x.STORE_NAME?.Trim(),
        //                    storeName,
        //                    StringComparison.OrdinalIgnoreCase)

        //                &&

        //                string.Equals(
        //                    x.BARCODE_NO?.Trim(),
        //                    barcode,
        //                    StringComparison.OrdinalIgnoreCase)
        //            );

        //            if (roll == null)
        //            {
        //                invalidBarcodes.Add(barcode);
        //                continue;
        //            }

        //            recordsToUpdate.Add(new TblFinFabRcvRtn
        //            {
        //                BatchNo = roll.BATCH_NO?.Trim(),

        //                StoreName = roll.STORE_NAME?.Trim(),

        //                CompanyName = roll.COMPANY_NAME,

        //                ProdId = roll.PROD_ID,

        //                ItemDescription = roll.ITEM_DESCRIPTION,

        //                BarcodeNo = roll.BARCODE_NO,

        //                AvailableQnty = roll.AVAILABLE_QNTY,

        //                CreatedAt = existingData.CreatedAt,

        //                CreatedBy = existingData.CreatedBy
        //            });
        //        }

        //        // 5. CHECK INVALID BARCODE

        //        if (invalidBarcodes.Any())
        //        {
        //            ModelState.AddModelError(
        //                string.Empty,
        //                "Invalid or unavailable Data: " +
        //                string.Join(", ", invalidBarcodes));

        //            await LoadBatchNo();

        //            return View(model);
        //        }

        //        // 6. UPDATE RECORDS

        //        await using var transaction =
        //            await _context.Database.BeginTransactionAsync();

        //        // First record updates existing ID
        //        var firstRecord = recordsToUpdate.First();

        //        existingData.BatchNo = firstRecord.BatchNo;
        //        existingData.StoreName = firstRecord.StoreName;
        //        existingData.CompanyName = firstRecord.CompanyName;
        //        existingData.ProdId = firstRecord.ProdId;
        //        existingData.ItemDescription = firstRecord.ItemDescription;
        //        existingData.BarcodeNo = firstRecord.BarcodeNo;
        //        existingData.AvailableQnty = firstRecord.AvailableQnty;

        //        // Update information
        //        existingData.UpdatedAt = DateTime.Now;
        //        existingData.UpdatedBy = User.Identity?.Name;

        //        // If multiple barcodes selected, insert remaining records
        //        if (recordsToUpdate.Count > 1)
        //        {
        //            var additionalRecords = recordsToUpdate
        //                .Skip(1)
        //                .Select(x => new TblFinFabRcvRtn
        //                {
        //                    BatchNo = x.BatchNo,
        //                    StoreName = x.StoreName,
        //                    CompanyName = x.CompanyName,
        //                    ProdId = x.ProdId,
        //                    ItemDescription = x.ItemDescription,
        //                    BarcodeNo = x.BarcodeNo,
        //                    AvailableQnty = x.AvailableQnty,
        //                    CreatedAt = DateTime.Now,
        //                    CreatedBy = User.Identity?.Name
        //                })
        //                .ToList();

        //            await _context.TblFinFabRcvRtn
        //                .AddRangeAsync(additionalRecords);
        //        }

        //        await _context.SaveChangesAsync();

        //        await transaction.CommitAsync();

        //        // 7. SUCCESS

        //        TempData["SuccessMessage"] =
        //            $"{recordsToUpdate.Count} Data updated successfully!";

        //        return RedirectToAction(
        //            nameof(FanishFabricReceiveReturnList));
        //    }
        //    catch (Exception ex)
        //    {
        //        _logger.LogError(
        //            ex,
        //            "Error updating Fabric Receive Return records.");

        //        ModelState.AddModelError(
        //            string.Empty,
        //            "Unable to update records. Please try again.");

        //        await LoadBatchNo();

        //        return View(model);
        //    }
        //}


        [HttpGet]
        public async Task<IActionResult> Delete(int id, string rrType)
        {
            var data = await _context.TblFinFabRcvRtn
                .FirstOrDefaultAsync(x =>
                    x.Ffrrid == id &&
                    x.RrType == rrType);

            if (data == null)
                return NotFound();

            ViewBag.RrType = rrType;

            return View(data);
        }


        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id, string rrType)
        {
            var data = await _context.TblFinFabRcvRtn
                .FirstOrDefaultAsync(x =>
                    x.Ffrrid == id &&
                    x.RrType == rrType);

            if (data == null)
            {
                TempData["ErrorMessage"] = "Record not found.";
                return RedirectToAction(nameof(FanishFabricReceiveReturnList),
                    new { rrType });
            }

            _context.TblFinFabRcvRtn.Remove(data);

            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = "Record deleted successfully.";

            return RedirectToAction(
                nameof(FanishFabricReceiveReturnList),
                new { rrType }
            );
        }

    }
}

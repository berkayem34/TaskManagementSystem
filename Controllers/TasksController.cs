using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using YourMvcProject.Data;
using YourMvcProject.Models;

namespace YourMvcProject.Controllers
{
    [Authorize]
    public class TasksController : Controller
    {
        private readonly ApplicationDbContext _db;
        private readonly Microsoft.AspNetCore.Hosting.IWebHostEnvironment _env;

        public TasksController(ApplicationDbContext db, Microsoft.AspNetCore.Hosting.IWebHostEnvironment env)
        {
            _db = db;
            _env = env;
        }

        private int CurrentUserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

       
        private const long MaxFileSizeBytes = 10 * 1024 * 1024; 
        private static readonly HashSet<string> AllowedExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".pdf", ".png", ".jpg", ".jpeg", ".docx", ".xlsx"
        };

        
        public async System.Threading.Tasks.Task<IActionResult> Index(string? category, YourMvcProject.Models.TaskStatus? status)
        {
            var q = _db.AppTasks
               .Include(t => t.Attachments)
               .Where(t => t.OwnerId == CurrentUserId);


            if (!string.IsNullOrWhiteSpace(category))
                q = q.Where(t => t.Category == category);

            if (status.HasValue)
                q = q.Where(t => t.Status == status.Value);

            ViewBag.SoonDate = DateOnly.FromDateTime(DateTime.Today.AddDays(2));

            var list = q.OrderBy(t => t.Status)
                        .ThenBy(t => t.DueDate == null)
                        .ThenBy(t => t.DueDate)
                        .ThenBy(t => t.DueTime)
                        .ToList();

            return View(list);
        }

        public IActionResult Create() => View();

        // ✅ Create: dosya ekleme desteği
        [HttpPost, ValidateAntiForgeryToken]
        public async System.Threading.Tasks.Task<IActionResult> Create(
            AppTask model,
            List<Microsoft.AspNetCore.Http.IFormFile>? files)
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            var now = TimeOnly.FromDateTime(DateTime.Now);

            if (model.DueDate is not null && model.DueDate < today)
                ModelState.AddModelError(nameof(model.DueDate), "Geçmiş bir tarihe görev eklenemez.");

            if (model.DueDate == today && model.DueTime is not null && model.DueTime < now)
                ModelState.AddModelError(nameof(model.DueTime), "Geçmiş bir saate görev eklenemez.");

            // Dosya validasyonu (format + 10MB)
            ValidateFiles(files);

            if (!ModelState.IsValid) return View(model);

            model.OwnerId = CurrentUserId;

            _db.AppTasks.Add(model);
            _db.SaveChanges(); // önce task id oluşsun

            // dosyaları kaydet + DB'ye attachment kayıtları
            SaveAttachments(model, files);

            return RedirectToAction(nameof(Index));
        }

        public async System.Threading.Tasks.Task<IActionResult> Edit(int id)
        {
            // ✅ Attachments da gelsin (Edit sayfasında listelemek için)
            var task = _db.AppTasks
                .Include(t => t.Attachments)
                .FirstOrDefault(t => t.Id == id && t.OwnerId == CurrentUserId);

            if (task == null) return NotFound();
            return View(task);
        }

        // ✅ Edit: yeni dosya ekleme desteği
        [HttpPost, ValidateAntiForgeryToken]
        public async System.Threading.Tasks.Task<IActionResult> Edit(
            int id,
            AppTask model,
            List<Microsoft.AspNetCore.Http.IFormFile>? files)
        {
            if (id != model.Id) return BadRequest();

            var task = _db.AppTasks
                .Include(t => t.Attachments)
                .FirstOrDefault(t => t.Id == id && t.OwnerId == CurrentUserId);

            if (task == null) return NotFound();

            var today = DateOnly.FromDateTime(DateTime.Today);
            var now = TimeOnly.FromDateTime(DateTime.Now);

            if (model.DueDate is not null && model.DueDate < today)
                ModelState.AddModelError(nameof(model.DueDate), "Geçmiş bir tarihe görev eklenemez.");

            if (model.DueDate == today && model.DueTime is not null && model.DueTime < now)
                ModelState.AddModelError(nameof(model.DueTime), "Geçmiş bir saate görev eklenemez.");

            ValidateFiles(files);

            if (!ModelState.IsValid) return View(model);

            task.Title = model.Title;
            task.Description = model.Description;
            task.Category = model.Category;
            task.Status = model.Status;
            task.DueDate = model.DueDate;
            task.DueTime = model.DueTime;

            // yeni eklenen dosyaları kaydet
            SaveAttachments(task, files);

            _db.SaveChanges();
            return RedirectToAction(nameof(Index));
        }

        public async System.Threading.Tasks.Task<IActionResult> Delete(int id)
        {
            var task = _db.AppTasks.FirstOrDefault(t => t.Id == id && t.OwnerId == CurrentUserId);
            if (task == null) return NotFound();
            return View(task);
        }

        // ✅ Task silinince: DB (cascade) + diskten klasör sil
        [HttpPost, ActionName("Delete"), ValidateAntiForgeryToken]
        public async System.Threading.Tasks.Task<IActionResult> DeleteConfirmed(int id)
        {
            var task = _db.AppTasks
                .Include(t => t.Attachments)
                .FirstOrDefault(t => t.Id == id && t.OwnerId == CurrentUserId);

            if (task != null)
            {
                _db.AppTasks.Remove(task);
                _db.SaveChanges();

                // Disk temizliği: /wwwroot/uploads/{OwnerId}/{TaskId}
                var folder = System.IO.Path.Combine(_env.WebRootPath, "uploads", task.OwnerId.ToString(), task.Id.ToString());
                if (System.IO.Directory.Exists(folder))
                {
                    System.IO.Directory.Delete(folder, true);
                }
            }
            return RedirectToAction(nameof(Index));
        }

        // ✅ Attachment indir
        // GET: /Tasks/DownloadAttachment/5
        [HttpGet]
        public IActionResult DownloadAttachment(int id)
        {
            var att = _db.Attachments
                .Include(a => a.Task)
                .FirstOrDefault(a => a.Id == id);

            if (att == null) return NotFound();

            // ✅ owner veya admin indirebilir
            if (att.Task.OwnerId != CurrentUserId && !User.IsInRole("Admin"))
                return Forbid();

            var physicalPath = System.IO.Path.Combine(
                _env.WebRootPath,
                att.StoragePath.TrimStart('/').Replace('/', System.IO.Path.DirectorySeparatorChar)
            );

            if (!System.IO.File.Exists(physicalPath)) return NotFound();

            var contentType = GetContentType(att.OriginalFileName);
            return PhysicalFile(physicalPath, contentType, att.OriginalFileName);
        }


        // ✅ Attachment önizle (PDF/PNG/JPG tarayıcıda açılır)
        // GET: /Tasks/PreviewAttachment/5
        [HttpGet]
        public IActionResult PreviewAttachment(int id)
        {
            var att = _db.Attachments
                .Include(a => a.Task)
                .FirstOrDefault(a => a.Id == id);

            if (att == null) return NotFound();

            // ✅ owner veya admin görüntüleyebilir
            if (att.Task.OwnerId != CurrentUserId && !User.IsInRole("Admin"))
                return Forbid();

            var physicalPath = System.IO.Path.Combine(
                _env.WebRootPath,
                att.StoragePath.TrimStart('/').Replace('/', System.IO.Path.DirectorySeparatorChar)
            );

            if (!System.IO.File.Exists(physicalPath)) return NotFound();

            var contentType = GetContentType(att.OriginalFileName);
            return PhysicalFile(physicalPath, contentType);
        }


        // ✅ Attachment sil
        // POST: /Tasks/DeleteAttachment
        [HttpPost, ValidateAntiForgeryToken]
        public IActionResult DeleteAttachment(int id)
        {
            var att = _db.Attachments
                .Include(a => a.Task)
                .FirstOrDefault(a => a.Id == id);

            if (att == null) return NotFound();

            if (att.Task.OwnerId != CurrentUserId && !User.IsInRole("Admin"))
                return Forbid();

            var physicalPath = System.IO.Path.Combine(
                _env.WebRootPath,
                att.StoragePath.TrimStart('/').Replace('/', System.IO.Path.DirectorySeparatorChar)
            );

            _db.Attachments.Remove(att);
            _db.SaveChanges();

            if (System.IO.File.Exists(physicalPath))
            {
                System.IO.File.Delete(physicalPath);
            }

            return RedirectToAction(nameof(Edit), new { id = att.TaskId });
        }


        [HttpGet]
        public async System.Threading.Tasks.Task<IActionResult> Stats()
        {
            var data = _db.AppTasks
                .Where(t => t.OwnerId == CurrentUserId)
                .GroupBy(t => t.Category)
                .Select(g => new
                {
                    Category = g.Key,
                    Done = g.Count(x => x.Status == YourMvcProject.Models.TaskStatus.Done),
                    NotDone = g.Count(x => x.Status != YourMvcProject.Models.TaskStatus.Done)
                })
                .ToList();

            return Json(data);
        }

        // ----------------- helpers -----------------

        private void ValidateFiles(List<Microsoft.AspNetCore.Http.IFormFile>? files)
        {
            if (files == null || files.Count == 0) return;

            foreach (var f in files)
            {
                if (f == null || f.Length == 0) continue;

                var ext = System.IO.Path.GetExtension(f.FileName ?? "");
                if (string.IsNullOrWhiteSpace(ext) || !AllowedExts.Contains(ext))
                {
                    ModelState.AddModelError("files", $"Desteklenmeyen dosya türü: {ext}. İzin verilenler: pdf, png, jpg, docx, xlsx");
                }

                if (f.Length > MaxFileSizeBytes)
                {
                    ModelState.AddModelError("files", $"Dosya 10MB sınırını aşıyor: {f.FileName}");
                }
            }
        }

        private void SaveAttachments(AppTask task, List<Microsoft.AspNetCore.Http.IFormFile>? files)
        {
            if (files == null || files.Count == 0) return;

            var baseFolder = System.IO.Path.Combine(_env.WebRootPath, "uploads", task.OwnerId.ToString(), task.Id.ToString());
            if (!System.IO.Directory.Exists(baseFolder))
                System.IO.Directory.CreateDirectory(baseFolder);

            foreach (var f in files)
            {
                if (f == null || f.Length == 0) continue;

                var ext = System.IO.Path.GetExtension(f.FileName ?? "");
                if (string.IsNullOrWhiteSpace(ext) || !AllowedExts.Contains(ext)) continue;
                if (f.Length > MaxFileSizeBytes) continue;

                var safeName = MakeSafeFileName(System.IO.Path.GetFileNameWithoutExtension(f.FileName ?? "file"));
                var storedFileName = $"{Guid.NewGuid():N}_{safeName}{ext}";

                var physicalPath = System.IO.Path.Combine(baseFolder, storedFileName);

                using (var stream = new System.IO.FileStream(physicalPath, System.IO.FileMode.Create))
                {
                    f.CopyTo(stream);
                }

                // DB path: /uploads/{ownerId}/{taskId}/{file}
                var relPath = $"/uploads/{task.OwnerId}/{task.Id}/{storedFileName}";

                var att = new Attachment
                {
                    TaskId = task.Id,
                    OriginalFileName = System.IO.Path.GetFileName(f.FileName ?? storedFileName),
                    StoragePath = relPath,
                    FileSize = f.Length,
                    UploadDate = DateTime.UtcNow,
                    UploaderUserId = task.OwnerId
                };

                _db.Attachments.Add(att);
            }

            _db.SaveChanges();
        }

        private string MakeSafeFileName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "file";
            foreach (var c in System.IO.Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');
            return name.Length > 60 ? name.Substring(0, 60) : name;
        }

        private string GetContentType(string fileName)
        {
            var ext = System.IO.Path.GetExtension(fileName ?? "").ToLowerInvariant();
            return ext switch
            {
                ".pdf" => "application/pdf",
                ".png" => "image/png",
                ".jpg" => "image/jpeg",
                ".jpeg" => "image/jpeg",
                ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                _ => "application/octet-stream"
            };
        }
    }
}

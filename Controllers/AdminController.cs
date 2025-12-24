using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using YourMvcProject.Data;
using YourMvcProject.Models;
using Microsoft.EntityFrameworkCore;

namespace YourMvcProject.Controllers
{
    [Authorize(Roles = "Admin")]
    public class AdminController : Controller
    {
        private readonly ApplicationDbContext _db;
        private readonly Microsoft.AspNetCore.Hosting.IWebHostEnvironment _env;

        [AllowAnonymous]
        [HttpGet]
        public IActionResult MakeAdmin(string email)
        {
            var u = _db.Users.FirstOrDefault(x => x.Email == email);
            if (u == null) return NotFound("User not found");

            u.Role = "Admin";
            _db.SaveChanges();

            return Ok($"OK: {u.Email} is now Admin. Logout/Login required.");
        }
        public AdminController(ApplicationDbContext db, Microsoft.AspNetCore.Hosting.IWebHostEnvironment env)
        {
            _db = db;
            _env = env;
        }

        // --- Attachment kuralları ---
        private const long MaxFileSizeBytes = 10 * 1024 * 1024; // 10MB
        private static readonly HashSet<string> AllowedExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".pdf", ".png", ".jpg", ".jpeg", ".docx", ".xlsx"
        };

        // ✅ 1) Herkesin görevlerini görüntüle
      
        public IActionResult AllTasks(string? category, YourMvcProject.Models.TaskStatus? status, int? userId)
        {
            var q = _db.AppTasks.AsQueryable();

            if (!string.IsNullOrWhiteSpace(category))
                q = q.Where(t => t.Category.Contains(category));

            if (status.HasValue)
                q = q.Where(t => t.Status == status.Value);

            if (userId.HasValue)
                q = q.Where(t => t.OwnerId == userId.Value);

            var tasks = q
                .OrderByDescending(t => t.Id)
                .ToList();

            ViewBag.UserMap = _db.Users
                .ToDictionary(u => u.Id, u => $"{u.Name} ({u.Email})");

            // dropdown için
            ViewBag.Users = _db.Users
                .OrderBy(u => u.Name)
                .Select(u => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
                {
                    Value = u.Id.ToString(),
                    Text = $"{u.Name} ({u.Email})"
                })
                .ToList();

            // mevcut filtre değerlerini view'da tutmak için
            ViewBag.Category = category ?? "";
            ViewBag.Status = status;
            ViewBag.UserId = userId;

            return View(tasks);
        }

        // ✅ 2) Görev Ata (GET)
        [HttpGet]
        public IActionResult Assign()
        {
            ViewBag.Users = _db.Users
                .OrderBy(u => u.Name)
                .Select(u => new SelectListItem
                {
                    Value = u.Id.ToString(),
                    Text = $"{u.Name} ({u.Email})"
                })
                .ToList();

            return View(new AppTask());
        }
       
        [HttpGet]
        public IActionResult TaskCharts()
        {
            return View();
        }

     
        [HttpGet]
        public IActionResult TaskStats()
        {
            var users = _db.Users
                .Select(u => new { u.Id, u.Name, u.Email })
                .ToList();

            var tasks = _db.AppTasks
                .Select(t => new { t.OwnerId, t.Status })
                .ToList();

            var data = users.Select(u => new
            {
                User = $"{u.Name} ({u.Email})",
                Done = tasks.Count(t => t.OwnerId == u.Id && t.Status == YourMvcProject.Models.TaskStatus.Done),
                NotDone = tasks.Count(t => t.OwnerId == u.Id && t.Status != YourMvcProject.Models.TaskStatus.Done)
            }).ToList();

            return Json(data);
        }




        // ✅ 3) Görev Ata (POST) + dosya ekleme
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Assign(
            AppTask model,
            int userId,
            List<Microsoft.AspNetCore.Http.IFormFile>? files)
        {
            if (string.IsNullOrWhiteSpace(model.Title))
                ModelState.AddModelError(nameof(model.Title), "Başlık zorunludur.");

            if (!_db.Users.Any(u => u.Id == userId))
                ModelState.AddModelError("userId", "Geçerli bir kullanıcı seçmelisin.");

            // Dosya validasyonu (format + 10MB)
            ValidateFiles(files);

            if (!ModelState.IsValid)
            {
                ViewBag.Users = _db.Users
                    .OrderBy(u => u.Name)
                    .Select(u => new SelectListItem
                    {
                        Value = u.Id.ToString(),
                        Text = $"{u.Name} ({u.Email})"
                    })
                    .ToList();

                return View(model);
            }

            // ✅ task owner seçilen kullanıcı
            model.OwnerId = userId;

            _db.AppTasks.Add(model);
            _db.SaveChanges(); // TaskId oluşsun

            // ✅ dosyaları kaydet + DB'ye attachment kayıtları
            // uploaderUserId: admin kimliği şart değil; 0 bırakıyoruz (istersen sonra admin id ekleriz)
            SaveAttachments(model, uploaderUserId: 0, files);

            TempData["Success"] = "Görev oluşturuldu, kullanıcıya atandı ve dosyalar eklendi.";
            return RedirectToAction(nameof(Assign));
        }
        [HttpGet]
        public IActionResult EditTask(int id)
        {
            var task = _db.AppTasks
                .Include(t => t.Attachments)
                .FirstOrDefault(t => t.Id == id);
            if (task == null) return NotFound();

            ViewBag.Users = _db.Users
                .OrderBy(u => u.Name)
                .Select(u => new SelectListItem
                {
                    Value = u.Id.ToString(),
                    Text = $"{u.Name} ({u.Email})"
                })
                .ToList();

            return View(task);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult EditTask(int id, AppTask model, int ownerId, List<Microsoft.AspNetCore.Http.IFormFile>? files)
        {
            var task = _db.AppTasks
                .Include(t => t.Attachments)
                .FirstOrDefault(t => t.Id == id);
            if (task == null) return NotFound();

            if (string.IsNullOrWhiteSpace(model.Title))
                ModelState.AddModelError(nameof(model.Title), "Başlık zorunludur.");

            if (!_db.Users.Any(u => u.Id == ownerId))
                ModelState.AddModelError("ownerId", "Geçerli bir kullanıcı seçmelisin.");

            if (!ModelState.IsValid)
            {
                ViewBag.Users = _db.Users
                    .OrderBy(u => u.Name)
                    .Select(u => new SelectListItem
                    {
                        Value = u.Id.ToString(),
                        Text = $"{u.Name} ({u.Email})"
                    })
                    .ToList();

                return View(model);
            }

            // ✅ güncelle
            task.Title = model.Title;
            task.Description = model.Description;
            task.Category = model.Category;
            task.Status = model.Status;
            task.DueDate = model.DueDate;
            task.DueTime = model.DueTime;
            task.OwnerId = ownerId; // istersen owner değiştirebilsin

            _db.SaveChanges();

            TempData["Success"] = "Görev güncellendi.";
            return RedirectToAction(nameof(AllTasks));
        }
        // ✅ Task silme
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Delete(int taskId)
        {
            var task = _db.AppTasks.FirstOrDefault(t => t.Id == taskId);
            if (task == null) return NotFound();

            _db.AppTasks.Remove(task);
            _db.SaveChanges();

            // Disk temizliği: /wwwroot/uploads/{OwnerId}/{TaskId}
            var folder = System.IO.Path.Combine(_env.WebRootPath, "uploads", task.OwnerId.ToString(), task.Id.ToString());
            if (System.IO.Directory.Exists(folder))
            {
                System.IO.Directory.Delete(folder, true);
            }

            TempData["Success"] = "Görev silindi.";
            return RedirectToAction(nameof(AllTasks));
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

        private void SaveAttachments(AppTask task, int uploaderUserId, List<Microsoft.AspNetCore.Http.IFormFile>? files)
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

                _db.Attachments.Add(new Attachment
                {
                    TaskId = task.Id,
                    OriginalFileName = System.IO.Path.GetFileName(f.FileName ?? storedFileName),
                    StoragePath = relPath,
                    FileSize = f.Length,
                    UploadDate = DateTime.UtcNow,
                    UploaderUserId = uploaderUserId
                });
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

    }
}

# NVIDIA Shader Cache Manager

A WPF (.NET 11) GUI utility for inspecting and selectively cleaning NVIDIA shader cache (`DXCache\*.nvph`).

[Русская версия ниже](#русский)

## Features
* Automatically detects the NVIDIA `DXCache` folder (`%LocalAppData%\NVIDIA\DXCache`, `%LocalAppData%Low\NVIDIA\PerDriverVersion\DXCache`, `__GL_SHADER_DISK_CACHE_PATH` / `NV_CACHE_PATH`, or a local `DXCache` subfolder) and resolves symbolic links / junctions to the actual target directory.
* Reads `.nvph` file headers to identify which application (`.exe`) owns each cache file.
* Groups cache files by application, showing file count, total size, last modified date, and lock status.
* Search by name, sort by size/date/name, and quick-select old caches (older than 7 or 14 days).
* Safe deletion of selected caches, skipping files locked by running processes.

## Build
Requires .NET 11 SDK (`net11.0-windows`):

```powershell
dotnet build -c Release
```

---

Created with Google Gemini.

---

<a id="русский"></a>
## Описание (Русский)

Утилита с графическим интерфейсом (WPF / .NET 11) для анализа и выборочной очистки кэша шейдеров NVIDIA (`DXCache\*.nvph`).

### Возможности
* Автоматически находит папку `DXCache` (`%LocalAppData%\NVIDIA\DXCache`, `%LocalAppData%Low\NVIDIA\PerDriverVersion\DXCache`, `__GL_SHADER_DISK_CACHE_PATH` / `NV_CACHE_PATH` или локальную подпапку `DXCache`) и переходит по симлинкам / Junction-ссылкам к реальному расположению кэша.
* Читает заголовки `.nvph`-файлов для определения приложения (`.exe`), к которому относится кэш.
* Группирует файлы по приложениям с подсчётом количества файлов, общего размера, даты последнего обновления и статуса блокировки.
* Поиск по имени, сортировка по размеру/дате/имени, быстрый выбор старого кэша (старше 7 или 14 дней).
* Безопасное удаление выбранного кэша с пропуском файлов, занятых запущенными процессами.

### Сборка
Требуется .NET 11 SDK (`net11.0-windows`):

```powershell
dotnet build -c Release
```

---

Создано с помощью Google Gemini.

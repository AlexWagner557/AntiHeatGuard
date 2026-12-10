namespace SysTempControl;

internal static class DiagnosticCommands
{
    internal static bool TryProbeFans(string[] args)
    {
        if (!args.Contains("--probe-fans")) return false;
        var path = Path.Combine(AppContext.BaseDirectory, "fan-probe.txt");
        try
        {
            new FanProbe(path).Run();
            MessageBox.Show($"Отчёт записан:\n{path}", "Разведка вентиляторов");
        }
        catch (Exception error)
        {
            File.AppendAllText(path, $"Пробник завершился ошибкой: {error}");
            MessageBox.Show($"Пробник упал, детали в отчёте:\n{path}", "Разведка вентиляторов");
        }
        return true;
    }

    internal static bool TrySaveIcons(string[] args)
    {
        if (!args.Contains("--save-icons")) return false;
        IconRenderer.SaveSamples(AppContext.BaseDirectory);
        return true;
    }

    internal static bool TrySaveAboutScreenshot(string[] args)
    {
        var arg = args.FirstOrDefault(value => value == "--about-shot"
            || value.StartsWith("--about-shot=", StringComparison.Ordinal));
        if (arg is null) return false;

        var separator = arg.IndexOf('=');
        var language = separator < 0 ? Strings.DefaultCode : arg[(separator + 1)..];
        using var about = new AboutForm(Strings.Load(language));
        using var timer = new System.Windows.Forms.Timer { Interval = 600 };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            try
            {
                using var shot = new Bitmap(about.Width, about.Height);
                using var graphics = Graphics.FromImage(shot);
                graphics.CopyFromScreen(about.Left, about.Top, 0, 0, about.Size);
                shot.Save(Path.Combine(AppContext.BaseDirectory, "about-shot.png"));
            }
            finally { about.Close(); }
        };
        about.Shown += (_, _) => timer.Start();
        Application.Run(about);
        return true;
    }

    /// <summary>--menu-shot: трей-меню с фиктивными данными в menu-shot.png (+ подменю в menu-shot-sub.png).</summary>
    internal static bool TrySaveMenuScreenshot(string[] args)
    {
        if (!args.Contains("--menu-shot")) return false;

        SensorReading[] readings =
        [
            new() { Id = "cpu", DisplayName = "CPU + GPU Intel", ShortName = "Int",
                Group = SensorGroup.Cpu, Thresholds = [40, 55, 70, 82, 95], Temperature = 69 },
            new() { Id = "ram0", DisplayName = "RAM DIMM #0", ShortName = "Ram0",
                Group = SensorGroup.Memory, Thresholds = [40, 55, 70, 82, 95], Temperature = 54.5f },
            new() { Id = "gpu", DisplayName = "GPU 5070", ShortName = "GPU",
                Group = SensorGroup.GpuDiscrete, Thresholds = [40, 55, 70, 82, 95], Temperature = 47.9f },
            new() { Id = "nvme", DisplayName = "NVMe KINGSTON", ShortName = "NVMe",
                Group = SensorGroup.Storage, Thresholds = [40, 55, 70, 82, 95], Temperature = 60 }
        ];
        FanReading[] fans =
        [
            new() { Id = "fan1", DisplayName = "Вентилятор 1", ShortName = "F1", Controllable = true, Rpm = 2100 },
            new() { Id = "fan2", DisplayName = "Вентилятор 2", ShortName = "F2", Controllable = true, Rpm = 2000 }
        ];
        var settings = new AppSettings
        {
            Profiles = ProfileLibrary.Defaults(),
            FanRules =
            [
                new FanRule { FanId = "fan1", SensorId = "cpu", EnterTemp = 75, MinPercent = 60, MaxPercent = 100 }
            ]
        };
        var commands = new TrayMenuCommands((_, _) => { }, (_, _) => { }, (_, _) => { }, _ => { },
            () => { }, () => { }, () => { }, _ => { }, _ => { }, _ => { }, _ => { }, _ => { },
            () => { }, () => { }, () => { }, () => { }, _ => { }, _ => { }, _ => { }, _ => { },
            _ => { }, () => { }, () => { }, () => { }, () => { }, () => { }, _ => { }, _ => { }, () => { });

        var menu = new TrayMenu(Strings.Load(Strings.DefaultCode))
            .Build(readings, fans, settings, ProfileLibrary.Optimal, commands);
        // Подменю снимаем первым: Dispose главного меню забирает и выпадайки.
        var submenu = menu.Items.OfType<ToolStripMenuItem>()
            .FirstOrDefault(item => item.HasDropDownItems);
        if (submenu is not null)
            SaveMenu(submenu.DropDown, "menu-shot-sub.png");
        SaveMenu(menu, "menu-shot.png");
        return true;

        static void SaveMenu(ToolStripDropDown menu, string fileName)
        {
            var size = menu.GetPreferredSize(Size.Empty);
            menu.SetBounds(0, 0, size.Width, size.Height);
            menu.CreateControl();
            // Имитация Opening: скругление применяется обработчиком темы.
            menu.Region = new Region(RoundedRectanglePath.Create(
                new Rectangle(0, 0, menu.Width, menu.Height), 8));
            using var shot = new Bitmap(menu.Width, menu.Height);
            menu.DrawToBitmap(shot, new Rectangle(0, 0, menu.Width, menu.Height));
            shot.Save(Path.Combine(AppContext.BaseDirectory, fileName));
            menu.Dispose();
        }
    }

    /// <summary>--settings-shot: окно настроек в settings-shot.png рядом с программой.</summary>
    internal static bool TrySaveSettingsScreenshot(string[] args)
    {
        var arg = args.FirstOrDefault(value => value == "--settings-shot"
            || value.StartsWith("--settings-shot=", StringComparison.Ordinal));
        if (arg is null) return false;

        var separator = arg.IndexOf('=');
        var tab = 0;
        var height = 0;
        if (separator >= 0)
        {
            var parts = arg[(separator + 1)..].Split(',');
            _ = int.TryParse(parts[0], out tab);
            if (parts.Length > 1)
                _ = int.TryParse(parts[1], out height);
        }

        SensorReading[] readings =
        [
            new() { Id = "cpu", DisplayName = "CPU Intel", ShortName = "Int",
                Group = SensorGroup.Cpu, Thresholds = [40, 55, 70, 82, 95], Temperature = 55 }
        ];
        FanReading[] fans =
        [
            new() { Id = "fan1", DisplayName = "Вентилятор 1", ShortName = "F1", Controllable = true, Rpm = 2100 },
            new() { Id = "fan2", DisplayName = "Вентилятор 2", ShortName = "F2", Controllable = true, Rpm = 2000 }
        ];
        var settings = new AppSettings
        {
            Profiles = ProfileLibrary.Defaults(),
            FanRules =
            [
                new FanRule { FanId = "fan1", SensorId = "cpu", EnterTemp = 75, MinPercent = 60, MaxPercent = 100 },
                new FanRule { FanId = "fan2", SensorId = "cpu", EnterTemp = 75, MinPercent = 60, MaxPercent = 100 }
            ],
            ProfileGroups =
            [
                new ProfileGroup { Name = "Игры", ProfileName = "Агрессивный",
                    Programs = ["game.exe", "launcher.exe"] },
                new ProfileGroup { Name = "Рендер", ProfileName = "Оптимальный",
                    Programs = ["blender.exe"] }
            ]
        };
        var commands = new TrayMenuCommands((_, _) => { }, (_, _) => { }, (_, _) => { }, _ => { },
            () => { }, () => { }, () => { }, _ => { }, _ => { }, _ => { }, _ => { }, _ => { },
            () => { }, () => { }, () => { }, () => { }, _ => { }, _ => { }, _ => { }, _ => { },
            _ => { }, () => { }, () => { }, () => { }, () => { }, () => { }, _ => { }, _ => { }, () => { });
        using var form = new SettingsForm(Strings.Load(Strings.DefaultCode), settings, readings, fans,
            DisplayMode.TrayAndWidget, ProfileLibrary.Optimal, commands, _ => { });
        form.SelectTab(tab);
        if (height > 200)
        {
            form.ClientSize = new Size(form.ClientSize.Width, height); // имитация переполнения
            form.Shown += (_, _) => form.ScrollContentToEnd();
        }
        form.TopMost = true; // иначе кадр может достаться окну поверх

        using var timer = new System.Windows.Forms.Timer { Interval = 800 };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            try
            {
                using var shot = new Bitmap(form.Width, form.Height);
                form.DrawToBitmap(shot, new Rectangle(0, 0, form.Width, form.Height));
                shot.Save(Path.Combine(AppContext.BaseDirectory, "settings-shot.png"));
            }
            finally { form.Close(); }
        };
        form.Shown += (_, _) => timer.Start();
        Application.Run(form);
        return true;
    }
}

using System.IO;
using System.Runtime.InteropServices.JavaScript;
using ImageViewer_AVN.Data.Enums;
using ImageViewer_AVN.DataModels.User;
using ImageViewer_AVN.Interfaces.ScrapingEngine;
using ImageViewer_AVN.Repos.LocalDB;

namespace ImageViewer_AVN.Services.ScrapingEngine;

// ═══════════════════════════════════════════════════════════════════════════════
//  GLOBAL  — cross-module settings and shared cookie store
// ═══════════════════════════════════════════════════════════════════════════════

public class GlobalContext : IGlobal
{
    private readonly UserTableRepo _userTableRepo;
    private readonly UserSettingsRepo _userSettingsRepo;
    private ImageViewerUser? _user;
    private ICookieCollection? _sharedCookies;

    public Task Initialization { get; }

    public GlobalContext(UserTableRepo userRepo, UserSettingsRepo userSettingsRepo)
    {
        _userTableRepo = userRepo;
        _userSettingsRepo = userSettingsRepo;
        Initialization = GetSettings();
    }

    private async Task GetSettings()
    {
        try
        {
            _user = await _userTableRepo.GetUserByEmail("test@test.com");
            if (_user == null) return;
            await _userSettingsRepo.GetUserSettingsByUserId(_user.UserId);
        }
        catch (Exception e)
        {
            await Console.Error.WriteLineAsync("Global.cs > GetSettings() EXCEPTION: " + e.Message);
        }
    }

    public string GetSetting(object key) =>
        _userSettingsRepo.Settings.GetValueOrDefault(key, "");

    public void SetSetting(string key, string value)
    {
        if (!_userSettingsRepo.Settings.TryGetValue(key, out var currentValue)) return;
        if (currentValue == value) return;
        _userSettingsRepo.Settings[key] = value;
        _ = SettingsKeys.Defaults.ContainsKey(key)
            ? _userSettingsRepo.SaveValueAsync(key)
            : _userSettingsRepo.UpdateUserSettingsById();
    }


    public void SetCookies(ICookieCollection cookies) =>
        _sharedCookies = cookies;

    public ICookieCollection? GetCookies() => _sharedCookies;
}
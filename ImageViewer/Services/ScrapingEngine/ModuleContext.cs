using System.DirectoryServices.ActiveDirectory;
using ImageViewer.Interfaces.ScrapingEngine;

namespace ImageViewer.Services.ScrapingEngine;

// ═══════════════════════════════════════════════════════════════════════════════
//  MODULE  — holds registration data (domains, settings, current domain)
// ═══════════════════════════════════════════════════════════════════════════════

public class ModuleContext : IModule
{
    public string Name { get; set; } = "";
    public bool Adult { get; set; }
    public string Domain { get; private set; } = "";

    public IDomainCollection Domains { get; } = new DomainCollection();
    public ISettingsCollection Settings { get; } = new SettingsCollection();

    public void SetActiveDomain(string domain) => Domain = domain;
}
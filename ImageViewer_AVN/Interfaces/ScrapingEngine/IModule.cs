namespace ImageViewer_AVN.Interfaces.ScrapingEngine;

public interface IModule
{
    string Name { get; set; }
    bool Adult { get; set; }
    string Domain { get; }
    IDomainCollection Domains { get; }
    ISettingsCollection Settings { get; }
}
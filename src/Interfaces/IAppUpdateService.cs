using System.IO;
using System.Net.Http;

using VR.WolverineTool.Models.Updates;

namespace VR.WolverineTool.Interfaces
{
    /// <summary>New versions of this app from its GitHub releases.</summary>
    public interface IAppUpdateService
    {
        /// <summary>False when the app was not installed by its installer (a copied folder or a developer build).</summary>
        bool CanInstall { get; }

        /// <summary>The latest release if it is newer than <paramref name="current"/>, otherwise null.</summary>
        /// <exception cref="HttpRequestException">GitHub can't be reached.</exception>
        /// <exception cref="IOException">The release has no usable installer.</exception>
        Task<AppUpdate?> FindAsync(Version current, CancellationToken cancellationToken);

        /// <summary>Downloads and checks the installer; returns its path.</summary>
        Task<string> DownloadAsync(AppUpdate update, IProgress<int>? progress, CancellationToken cancellationToken);

        /// <summary>Starts the installer, which updates this folder and starts the app again. False when it couldn't be started.</summary>
        bool TryInstall(AppUpdate update, string setupPath);

        void DeleteDownloads();
    }
}

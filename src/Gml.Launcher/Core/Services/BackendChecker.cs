using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia.Controls;
using Gml.Client;
using Gml.Client.Interfaces;
using Gml.Launcher.Assets;
using Gml.Launcher.Core.Exceptions;
using Gml.Launcher.Core.Services;
using Sentry;
using Splat;

namespace Gml.Launcher.Core.Services;

public class BackendChecker: IBackendChecker
{
    private readonly IGmlClientManager _manager;
    public IGmlClientManager Manager => _manager;
    public bool IsOffline => GlobalVariables.BackendInactive;

    public BackendChecker(
        IGmlClientManager? manager=null)
    {
        _manager = manager ?? Locator.Current.GetService<IGmlClientManager>()
            ?? throw new ServiceNotFoundException(typeof(IGmlClientManager));
    }

    public async Task UpdateBackendStatus()
    {
        GlobalVariables.BackendInactive = _manager is GmlClientManager client
            ? !await client.SelectBackendAsync(ResourceKeysDictionary.SecondaryHost)
            : !await BackendIsActive();
    }

    public Task<bool> BackendIsActive() => GmlClientManager.CheckApiAsync(_manager.HostUri.ToString());
}


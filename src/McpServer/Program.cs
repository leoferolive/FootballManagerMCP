using McpServer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

// Explicit entry point (not top-level statements): those would declare a Program type that clashes with the API's in the
// test project, which references both.
internal static class McpEntryPoint
{
    private static async Task<int> Main(string[] args)
    {
        McpTransport transport;
        bool readOnly;
        try
        {
            var config = new ConfigurationBuilder().AddEnvironmentVariables().AddCommandLine(args).Build();
            transport = TransportSettings.ResolveTransport(config[TransportSettings.TransportSetting]);
            // Remote access is read-only unless asked otherwise; a local stdio session can change the game.
            readOnly = TransportSettings.ResolveReadOnly(config[TransportSettings.ReadOnlySetting], defaultValue: transport == McpTransport.Http);
        }
        catch (InvalidOperationException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 1;
        }

        IHost host;
        try
        {
            host = transport == McpTransport.Http ? McpHost.BuildHttp(args) : McpHost.BuildStdio(args, readOnly);
        }
        catch (InvalidOperationException exception)
        {
            // A bad setting (API address, autostart, token...): stop before the server starts, naming it.
            Console.Error.WriteLine(exception.Message);
            return 1;
        }

        await host.RunAsync();
        return 0;
    }
}

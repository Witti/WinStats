using System.Security;

namespace WinStats.Core;

/// <summary>Texts Windows needs to start WinStats at sign-in.</summary>
public static class AutostartTask
{
    /// <summary>The value for the registry "Run" key: the path in quotes, so spaces are safe.</summary>
    public static string RunCommand(string exePath) => $"\"{exePath}\"";

    /// <summary>
    /// Task Scheduler definition that starts the app when <paramref name="userAccount"/> signs in.
    /// With <paramref name="elevated"/> it runs with administrator rights and without a UAC prompt.
    /// Written for "schtasks /create /xml", because its plain options stop a task after 72 hours,
    /// skip it on battery power and run it at low priority.
    /// </summary>
    public static string BuildXml(string exePath, string userSid, string userAccount, bool elevated = true) =>
        $"""
        <?xml version="1.0" encoding="UTF-16"?>
        <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
          <RegistrationInfo>
            <Description>Starts WinStats at sign-in.</Description>
          </RegistrationInfo>
          <Triggers>
            <LogonTrigger>
              <Enabled>true</Enabled>
              <UserId>{Escape(userAccount)}</UserId>
            </LogonTrigger>
          </Triggers>
          <Principals>
            <Principal id="Author">
              <UserId>{Escape(userSid)}</UserId>
              <LogonType>InteractiveToken</LogonType>
              <RunLevel>{(elevated ? "HighestAvailable" : "LeastPrivilege")}</RunLevel>
            </Principal>
          </Principals>
          <Settings>
            <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
            <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
            <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
            <AllowStartOnDemand>true</AllowStartOnDemand>
            <Enabled>true</Enabled>
            <Hidden>false</Hidden>
            <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
            <Priority>4</Priority>
          </Settings>
          <Actions Context="Author">
            <Exec>
              <Command>{Escape(exePath)}</Command>
            </Exec>
          </Actions>
        </Task>
        """;

    private static string Escape(string text) => SecurityElement.Escape(text) ?? "";
}

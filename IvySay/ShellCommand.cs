namespace IvySay;

// How a spoken shell command reaches cmd.exe.
//
// The previous code passed `/d /s /c <command>` through ArgumentList. With /s, cmd.exe applies
// its own quote-stripping rules to the remainder, so the boundaries between "our argument" and
// "the command's arguments" depended on cmd's parser rather than ours. `/d /c` with a single
// explicitly quoted argument is the documented form: the first and last quote are consumed and
// everything between them is the command, untouched.
internal static class ShellCommand
{
    // cmd.exe treats these as command separators; they are allowed because a spoken command is
    // a command, but the string must never be able to break OUT of its quoting, which is what
    // the checks below guarantee.
    internal static string Wrap(string command)
    {
        if (!VoiceCommand.ValidShell(command)) throw new ArgumentException("The spoken command is not a valid shell command.", nameof(command));
        // A literal double quote would end our quoting early. Refuse rather than guess, because
        // a mis-guessed escape in a shell is exactly how arguments get reinterpreted.
        if (command.Contains('"')) throw new ArgumentException("The command contains a double quote, which Ivy Say will not pass to a shell.", nameof(command));
        return "\"" + command + "\"";
    }
}

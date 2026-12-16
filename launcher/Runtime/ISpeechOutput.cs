namespace Ff8.Launcher.Accessibility;

internal interface ISpeechOutput
{
    bool Speak(string text, bool interrupt);
}

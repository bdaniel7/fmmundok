namespace RobertsRadio.Core.Models;

public sealed record NavItem(int Key, string Name, int Type, int SubType)
{
    public bool IsContainer => Type == 0;
    public bool IsPlayable => Type == 1;
}

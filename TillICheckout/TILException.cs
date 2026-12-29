namespace TillICheckout;

public class TILException(string message, int? line = null, int? column = null) : Exception(message)
{
    public int? Line => line;
    public int? Column => column;
}

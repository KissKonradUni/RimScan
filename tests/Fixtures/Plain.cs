// A mod that does nothing of interest.
namespace Plain;

public class Counter
{
    private int count;

    public string Next() => "Number " + ++count;
}

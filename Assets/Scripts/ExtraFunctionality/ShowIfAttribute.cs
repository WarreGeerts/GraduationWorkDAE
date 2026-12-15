using UnityEngine;

public class ShowIfAttribute : PropertyAttribute
{
    public readonly string conditionField;
    public readonly bool invert;

    public ShowIfAttribute(string conditionField, bool invert = false)
    {
        this.conditionField = conditionField;
        this.invert = invert;
        order = -1000;
    }
}
using System.Reflection;
using UnityEditor;
using UnityEngine;

[CustomPropertyDrawer(typeof(ShowIfAttribute))]
public class ShowIfDrawer : PropertyDrawer
{
    bool ShouldShow(SerializedProperty property)
    {
        var attr = (ShowIfAttribute)attribute;

        string path = property.propertyPath;
        int lastDot = path.LastIndexOf('.');
        string conditionPath = lastDot >= 0
            ? path.Substring(0, lastDot + 1) + attr.conditionField
            : attr.conditionField;

        SerializedProperty condition = property.serializedObject.FindProperty(conditionPath);

        if (condition == null || condition.propertyType != SerializedPropertyType.Boolean)
        {
            Debug.LogWarning($"[ShowIf] Bool field '{attr.conditionField}' not found for '{property.name}'.");
            return true; 
        }

        return condition.boolValue != attr.invert;
    }

    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
    {
        return ShouldShow(property)
            ? EditorGUI.GetPropertyHeight(property, label, true)
            : -EditorGUIUtility.standardVerticalSpacing; 
    }

    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        if (!ShouldShow(property)) return;

        var range = fieldInfo.GetCustomAttribute<RangeAttribute>();
        if (range != null)
        {
            if (property.propertyType == SerializedPropertyType.Integer)
                EditorGUI.IntSlider(position, property, (int)range.min, (int)range.max, label);
            else if (property.propertyType == SerializedPropertyType.Float)
                EditorGUI.Slider(position, property, range.min, range.max, label);
            else
                EditorGUI.PropertyField(position, property, label, true);
            return;
        }

        EditorGUI.PropertyField(position, property, label, true);

        var min = fieldInfo.GetCustomAttribute<MinAttribute>();
        if (min != null)
        {
            if (property.propertyType == SerializedPropertyType.Integer)
                property.intValue = Mathf.Max((int)min.min, property.intValue);
            else if (property.propertyType == SerializedPropertyType.Float)
                property.floatValue = Mathf.Max(min.min, property.floatValue);
        }
    }
}
using System.Collections;
using System.Globalization;
using NewLife.Serialization;

namespace NewLife.AI.Tools;

/// <summary>审批参数绑定比较器：以解析后的 JSON 结构判断审批单记录的参数与实际调用参数是否一致</summary>
internal static class ToolApprovalArgumentHelper
{
    /// <summary>判断实际调用参数是否仍等价于用户审批时看到的参数</summary>
    /// <param name="approvedArguments">审批单记录的原始参数；缺失或无法解析时直接判定不匹配</param>
    /// <param name="actualArguments">恢复消息中工具调用携带的实际参数</param>
    /// <returns>规范化后等价返回 true；任一参数缺失、无法解析或结构不同返回 false</returns>
    public static Boolean AreEquivalent(String? approvedArguments, String? actualArguments)
    {
        // 旧检查点可能没有记录原始参数：不能以“当前参数也缺失”推断为等价，必须重新审批。
        if (String.IsNullOrWhiteSpace(approvedArguments)) return false;
        if (!TryParse(approvedArguments, out var approved)) return false;

        // 无参数工具在部分协议中以空字符串/缺省形式到达；当前参数缺失按空对象解释，审批单缺失仍在上方失败关闭。
        var actualJson = String.IsNullOrWhiteSpace(actualArguments) ? "{}" : actualArguments;
        if (!TryParse(actualJson, out var actual)) return false;

        return JsonEquals(approved, actual);
    }

    /// <summary>解析 JSON 文本；空值、JSON null 与解析失败都返回 false</summary>
    private static Boolean TryParse(String json, out Object? value)
    {
        value = null;
        try
        {
            value = new JsonParser(json).Decode();
        }
        catch
        {
            return false;
        }
        // 工具参数必须是 JSON 对象或数组；解析器即使宽容接受裸字符串等形态，也不能当作可绑定参数
        return value is IDictionary or IList or IDictionary<String, Object>;
    }

    /// <summary>递归比较解析后的 JSON 值：对象忽略键序，数组保持顺序，数值忽略整型/浮点包装差异</summary>
    private static Boolean JsonEquals(Object? left, Object? right)
    {
        if (ReferenceEquals(left, right)) return true;
        if (left == null || right == null) return false;

        if (left is String || right is String)
            return left is String leftText && right is String rightText && String.Equals(leftText, rightText, StringComparison.Ordinal);

        if (IsNumber(left) && IsNumber(right)) return NumberEquals(left, right);

        var leftEntries = ToMap(left);
        var rightEntries = ToMap(right);
        if (leftEntries != null || rightEntries != null)
        {
            if (leftEntries == null || rightEntries == null || leftEntries.Count != rightEntries.Count) return false;

            foreach (var item in leftEntries)
            {
                if (!rightEntries.TryGetValue(item.Key, out var rightValue) || !JsonEquals(item.Value, rightValue)) return false;
            }
            return true;
        }

        if (left is IEnumerable leftItems && right is IEnumerable rightItems)
        {
            var leftEnumerator = leftItems.GetEnumerator();
            var rightEnumerator = rightItems.GetEnumerator();
            try
            {
                while (true)
                {
                    var hasLeft = leftEnumerator.MoveNext();
                    var hasRight = rightEnumerator.MoveNext();
                    if (hasLeft != hasRight) return false;
                    if (!hasLeft) return true;
                    if (!JsonEquals(leftEnumerator.Current, rightEnumerator.Current)) return false;
                }
            }
            finally
            {
                (leftEnumerator as IDisposable)?.Dispose();
                (rightEnumerator as IDisposable)?.Dispose();
            }
        }

        return Object.Equals(left, right);
    }

    /// <summary>把 JSON 对象字典转为字符串键映射；非字符串键视为无法安全比较</summary>
    private static Dictionary<String, Object?>? ToMap(Object value)
    {
        if (value is IDictionary<String, Object> generic)
        {
            var genericMap = new Dictionary<String, Object?>(StringComparer.Ordinal);
            foreach (var item in generic)
                genericMap[item.Key] = item.Value;
            return genericMap;
        }

        if (value is not IDictionary dictionary) return null;

        var map = new Dictionary<String, Object?>(StringComparer.Ordinal);
        foreach (DictionaryEntry entry in dictionary)
        {
            if (entry.Key is not String key) return null;
            map[key] = entry.Value;
        }
        return map;
    }

    /// <summary>判断是否为 JSON 数值类型</summary>
    private static Boolean IsNumber(Object value)
        => value is Byte or SByte or Int16 or UInt16 or Int32 or UInt32 or Int64 or UInt64 or Single or Double or Decimal;

    /// <summary>比较两个 JSON 数值；优先用 Decimal 保留整数精度，超出范围时退回 Double</summary>
    private static Boolean NumberEquals(Object left, Object right)
    {
        try
        {
            var leftDecimal = Convert.ToDecimal(left, CultureInfo.InvariantCulture);
            var rightDecimal = Convert.ToDecimal(right, CultureInfo.InvariantCulture);
            return leftDecimal == rightDecimal;
        }
        catch
        {
            try
            {
                var leftDouble = Convert.ToDouble(left, CultureInfo.InvariantCulture);
                var rightDouble = Convert.ToDouble(right, CultureInfo.InvariantCulture);
                return leftDouble.Equals(rightDouble);
            }
            catch
            {
                return false;
            }
        }
    }
}

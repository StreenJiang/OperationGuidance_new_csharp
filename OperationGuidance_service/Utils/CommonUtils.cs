using log4net;
using OperationGuidance_service.Attributes;
using System.Drawing.Imaging;
using System.Reflection;

namespace OperationGuidance_service.Utils {
    public static class CommonUtils {
        private static ILog logger = SystemUtils.GetLogger(typeof(CommonUtils));

        /// <summary>
        /// 先对 Key 做快照再删除，避免在枚举字典时修改字典抛 InvalidOperationException。
        /// </summary>
        public static void SafeRemoveWhere<TKey, TValue>(
                Dictionary<TKey, TValue> dict, Func<TKey, bool> predicate) where TKey : notnull {
            foreach (TKey key in dict.Keys.Where(predicate).ToList()) {
                dict.Remove(key);
            }
        }

        public static string GetBaseDirectory() {
            string baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
            string visualStudioDebugPath = "\\OperationGuidance_new\\bin\\Debug\\net6.0-windows";
            if (baseDirectory.Contains(visualStudioDebugPath)) {
                baseDirectory = baseDirectory.Replace(visualStudioDebugPath, "");
            }
            string visualStudioDebugPath2 = "\\bin\\Debug\\net6.0-windows";
            if (baseDirectory.Contains(visualStudioDebugPath2)) {
                baseDirectory = baseDirectory.Replace(visualStudioDebugPath2, "");
            }
            return baseDirectory;
        }

        public static Point PointStringToPoint(string? pointString) {
            if (pointString != null) {
                string[] pointStringArr = pointString.Replace("{X=", "").Replace("Y=", "").Replace("}", "").Split(",");
                return new Point(int.Parse(pointStringArr[0]), int.Parse(pointStringArr[1]));
            }
            return new(0, 0);
        }

        public static string ImageToBase64(Image image) {
            if (image == null) {
                return string.Empty;
            }
            using MemoryStream meoryStream = new();
            image.Save(meoryStream, ImageFormat.Png);
            string iamgeBase64 = Convert.ToBase64String(meoryStream.ToArray());
            // Must dispose to release image object
            meoryStream.Dispose();
            return iamgeBase64;
        }

        public static Image? ImageBase64ToImage(string? imageBase64) {
            if (imageBase64 == null || string.IsNullOrEmpty(imageBase64)) {
                return null;
            }
            byte[] bytes = Convert.FromBase64String(imageBase64);
            using (MemoryStream meoryStream = new(bytes, 0, bytes.Length)) {
                meoryStream.Write(bytes, 0, bytes.Length);
                return Image.FromStream(meoryStream);
            }
        }

        public static string ListToString(List<int> list) {
            return !list.Any() ? "" : string.Join(",", list);
        }

        public static List<int> StringToList(string str) {
            string[] strings = str.Split(",");
            List<int> list = new();

            if (strings.Count() > 0) {
                try {
                    foreach (string item in strings) {
                        list.Add(int.Parse(item));
                    }
                } catch (Exception e) {
                    logger.Error($"Method[StringToList] throwing exception: e = {e}");
                    throw e;
                }
            }
            return list;
        }

        /// <summary>
        /// 根据对象对应的属性名将值赋予新对象，参数用 object 是想同时支持List和object
        /// </summary>
        /// <param name="objFrom">base对象（使用object就可以传入List对象）</param>
        /// <param name="objTo">新对象（同上）</param>
        public static void ObjectConverter<FROM, TO>(object objFrom, object? objTo) where TO : new() {
            if (objTo == null) {
                objTo = new();
            }
            if (objFrom is ICollection<FROM>) {
                if (objTo is ICollection<TO>) {
                    ICollection<FROM> froms = (ICollection<FROM>) objFrom;
                    ICollection<TO> tos = (ICollection<TO>) objTo;
                    foreach (FROM from in froms) {
                        if (from != null) {
                            TO to = new();
                            ObjectConverter<FROM, TO>(from, to);
                            tos.Add(to);
                        }
                    }
                } else {
                    throw new ArgumentException("If objFrom is List or some ICollection, objTo should be the same type to objFrom. " +
                        "Now objFrom is <" + objFrom.GetType() + "> while objTo is <" + objTo.GetType() + ">");
                }
            } else {
                Type type1 = objFrom.GetType();
                Type type2 = objTo.GetType();
                PropertyInfo[] props1 = type1.GetProperties();
                List<PropertyInfo> props2 = type2.GetProperties(BindingFlags.Public | BindingFlags.Instance).ToList();
                Dictionary<string, PropertyInfo> p1Dict = props1.ToDictionary(p => p.Name);
                foreach (PropertyInfo p2 in props2) {
                    if (p1Dict.ContainsKey(p2.Name)) {
                        Type sourceType = p1Dict[p2.Name].PropertyType;
                        Type targetType = p2.PropertyType;
                        bool typesCompatible = targetType.IsAssignableFrom(sourceType);
                        // Also accept Nullable<T> -> T (unwrap nullable when source is nullable but target is not)
                        if (!typesCompatible && sourceType.IsGenericType
                            && sourceType.GetGenericTypeDefinition() == typeof(Nullable<>)) {
                            typesCompatible = targetType.IsAssignableFrom(Nullable.GetUnderlyingType(sourceType));
                        }
                        if (typesCompatible) {
                            object? value = p1Dict[p2.Name].GetValue(objFrom);
                            // Skip null source values for non-nullable value types (can't assign null to int)
                            if (value != null || !targetType.IsValueType || Nullable.GetUnderlyingType(targetType) != null) {
                                p2.SetValue(objTo, value);
                            }
                        }
                    } else {
                        IEnumerable<Attribute> enumerable = p2.GetCustomAttributes();
                        foreach (Attribute a in enumerable) {
                            if (a is ConvertPropertyAttribute) {
                                ConvertPropertyAttribute attr = (ConvertPropertyAttribute) a;
                                if (attr.SourceName != null && p1Dict.ContainsKey(attr.SourceName)) {
                                    p2.SetValue(objTo, p1Dict[attr.SourceName].GetValue(objFrom));
                                }
                                break;
                            }
                        }
                    }
                }
            }
        }

        public static T CannotBeNull<T>(T? obj) {
            if (obj == null) {
                throw new NullReferenceException("This obj can not be null, please check out the root cause.");
            }
            return obj;
        }
    }
}

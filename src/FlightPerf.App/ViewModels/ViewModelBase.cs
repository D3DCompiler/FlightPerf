using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace FlightPerf.App.ViewModels
{
    /// <summary>视图模型基类:属性变更通知与批量刷新。</summary>
    public abstract class ViewModelBase : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        protected void Raise(string name)
        {
            PropertyChangedEventHandler h = PropertyChanged;
            if (h != null) { h(this, new PropertyChangedEventArgs(name)); }
        }

        protected bool Set<T>(ref T field, T value, [CallerMemberName] string name = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) { return false; }
            field = value;
            Raise(name);
            return true;
        }

        /// <summary>触发所有公开属性的变更通知(计算完成后整体刷新界面)。</summary>
        public void RaiseAll()
        {
            PropertyInfo[] props = GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance);
            for (int i = 0; i < props.Length; i++)
            {
                if (props[i].CanRead && props[i].GetIndexParameters().Length == 0)
                {
                    Raise(props[i].Name);
                }
            }
        }
    }

    /// <summary>结果表的一行(键值)。注意:WPF 数据绑定只能绑定属性,不能绑定字段。</summary>
    public sealed class KV
    {
        public string K { get; set; }
        public string V { get; set; }
        public string Hint { get; set; }

        public KV()
        {
            K = "";
            V = "";
            Hint = "";
        }

        public KV(string k, string v)
        {
            K = k;
            V = v;
            Hint = "";
        }

        public KV(string k, string v, string hint)
        {
            K = k;
            V = v;
            Hint = hint;
        }
    }

    /// <summary>多列结果表的一行。同样必须使用属性而非字段。</summary>
    public sealed class Row
    {
        public string A { get; set; }
        public string B { get; set; }
        public string C { get; set; }
        public string D { get; set; }
        public string E { get; set; }

        public Row()
        {
            A = ""; B = ""; C = ""; D = ""; E = "";
        }

        public Row(string a, string b, string c, string d, string e)
        {
            A = a; B = b; C = c; D = d; E = e;
        }
    }
}

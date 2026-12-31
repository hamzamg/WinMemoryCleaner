// Copyright (c) Igor Mundstein.
// SPDX-License-Identifier: GPL-3.0-only
// Source: https://github.com/IgorMundstein/WinMemoryCleaner

using System;
using System.ComponentModel;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Threading;

namespace WinMemoryCleaner
{
    /// <summary>A base class for objects of which the properties must be observable.</summary>
    public abstract class ObservableObject : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        public void RaisePropertyChanged([CallerMemberName] string propertyName = null)
        {
            var handler = PropertyChanged;

            if (handler == null)
            {
                return;
            }

            var dispatcher = System.Windows.Application.Current != null ? System.Windows.Application.Current.Dispatcher : null;

            if (dispatcher != null && !dispatcher.CheckAccess())
            {
                if (dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
                {
                    return;
                }

                dispatcher.BeginInvoke(new Action(() => handler(this, new PropertyChangedEventArgs(propertyName))), DispatcherPriority.DataBind);
                return;
            }

            handler(this, new PropertyChangedEventArgs(propertyName));
        }

        public void RaisePropertyChanged<T>(Expression<Func<T>> expression)
        {
            var handler = PropertyChanged;

            if (handler != null && expression != null)
            {
                var body = expression.Body as MemberExpression;

                if (body != null)
                {
                    var property = body.Member as PropertyInfo;

                    if (property != null)
                    {
                        var propertyName = property.Name;

                        if (!string.IsNullOrEmpty(propertyName))
                        {
                            RaisePropertyChanged(propertyName);
                        }
                    }
                }
            }
        }

        public void Refresh()
        {
            RaisePropertyChanged("Value");
        }
    }
}

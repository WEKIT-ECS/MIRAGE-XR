using System;
using UnityEngine;

namespace MirageXR
{
    public class DateTimePickerSpatialView : DateTimePickerView
    {
        public override void Initialization(Action<PopupBase> onClose, params object[] args)
        {
            base.Initialization(onClose, args);
            transform.localScale = Vector3.one;
        }
    }
}

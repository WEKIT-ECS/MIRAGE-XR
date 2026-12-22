using UnityEngine;

namespace MirageXR
{
    public class DateTimePickerSpatialView : DateTimePickerView
    {
        protected override void EnsureUiBuilt()
        {
            base.EnsureUiBuilt();
            transform.localScale = Vector3.one;
        }
    }
}

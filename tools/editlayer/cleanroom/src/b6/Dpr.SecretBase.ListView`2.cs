namespace Dpr.SecretBase
{
    public partial class ListView<T, Data> where T : global::Dpr.SecretBase.SelectItemBase<Data>
    {
        // Adds a row for data at the end of the list and returns its place, counted from 0.
        public virtual int AddItem(Data data)
        {
            T row = global::UnityEngine.Object.Instantiate(itemBase, content);

            // The template is often switched off, and a row finds its own parts only once it is active.
            row.gameObject.SetActive(true);
            row.SetData(data);

            itemList.Add(row);
            return itemList.Count - 1;
        }
    }
}

namespace MVC.BLL.Common
{
    // Chat and support pages show the latest messages only; "Load earlier messages" asks for one more page
    public static class MessagePaging
    {
        public const int PageSize = 50;
        public const int MaxLimit = 2000;

        // Any value from the query string becomes a whole number of pages between PageSize and MaxLimit
        public static int Normalize(int? limit)
        {
            if (limit is null or < PageSize)
                return PageSize;
            var pages = (Math.Min(limit.Value, MaxLimit) + PageSize - 1) / PageSize;
            return pages * PageSize;
        }
    }
}

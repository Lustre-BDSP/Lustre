namespace Dpr.DigFossil
{
    public partial class DigMasterDataManager
    {
        /// <summary>Gives a copy of the shape (row, column) turned a quarter to the right.</summary>
        public static T[,] ShapeRotationRight<T>(in T[,] inDst)
        {
            int newRows = inDst.GetLength(1);
            int newColumns = inDst.GetLength(0);
            var turned = new T[newRows, newColumns];

            for (int row = 0; row < newRows; row++)
            {
                for (int column = 0; column < newColumns; column++)
                {
                    // Each new row is an old column, read from the bottom up.
                    turned[row, column] = inDst[newColumns - 1 - column, row];
                }
            }

            return turned;
        }

        /// <summary>Shape string (every row terminated by '.') -> char[rows, columns]; null for no rows or no columns.</summary>
        private static char[,] ToShape(in string inShape)
        {
            string stripped = inShape.Replace(".", "");

            int height = inShape.Length - stripped.Length;
            if (height == 0)
            {
                return null;
            }

            int width = stripped.Length / height;
            if (width == 0)
            {
                return null;
            }

            // Leftover characters (length not a multiple of height) throw IndexOutOfRangeException, as shipped.
            char[,] shape = new char[height, width];
            for (int i = 0; i < stripped.Length; i++)
            {
                shape[i / width, i % width] = stripped[i];
            }

            return shape;
        }
    }
}

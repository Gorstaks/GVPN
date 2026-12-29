// Build the embedded IPv4 index from DB-IP City Lite CSV (CC BY 4.0).
// Compile with csc /out:bin\PackGeo.exe tools\PackGeo.cs
// Run bin\PackGeo.exe bin\dbip.csv.gz dbip-v4.gz
using System;
using System.IO;
using System.IO.Compression;
using System.Globalization;

class PackGeo
{
    static uint Ip(string row, int start, int end)
    {
        uint address = 0, part = 0;
        for (int i = start; i < end; i++)
        {
            if (row[i] == '.') { address = (address << 8) | part; part = 0; }
            else part = part * 10 + (uint)(row[i] - '0');
        }
        return (address << 8) | part;
    }

    static short Coordinate(string text)
    {
        return checked((short)Math.Round(double.Parse(text, CultureInfo.InvariantCulture) * 100));
    }

    static void Main(string[] args)
    {
        using (var input = new StreamReader(new GZipStream(File.OpenRead(args[0]), CompressionMode.Decompress)))
        using (var output = new BinaryWriter(new GZipStream(File.Create(args[1]), CompressionMode.Compress)))
        {
            string row;
            long next = 0;
            int count = 0;
            while ((row = input.ReadLine()) != null)
            {
                int first = row.IndexOf(',');
                if (row.IndexOf(':', 0, first) >= 0) break;
                int second = row.IndexOf(',', first + 1);
                uint start = Ip(row, 0, first), end = Ip(row, first + 1, second);
                if (start < next || start > end) throw new InvalidDataException(row);
                if (start != next) { output.Write((uint)next); output.Write(int.MinValue); count++; }
                next = (long)end + 1;
                // Parse from the right because quoted cities can contain commas.
                int last = row.LastIndexOf(','), prev = row.LastIndexOf(',', last - 1);
                short lat = Coordinate(row.Substring(prev + 1, last - prev - 1));
                short lon = Coordinate(row.Substring(last + 1));
                output.Write(start);
                if ((lat == 0 && lon == 0) || row.Substring(second + 4, 3) == "ZZ,")
                    output.Write(int.MinValue);
                else { output.Write(lat); output.Write(lon); }
                count++;
            }
            if (next != 4294967296L) throw new InvalidDataException("Incomplete IPv4 coverage: " + next);
            Console.WriteLine(count + " IPv4 ranges");
        }
    }
}

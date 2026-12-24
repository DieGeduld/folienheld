Console.OutputEncoding = System.Text.Encoding.UTF8;   // Windows nähme sonst einen alten Zeichensatz
return await Folienheld.Pruefung.Checks.Run(Console.WriteLine, args) == 0 ? 0 : 1;

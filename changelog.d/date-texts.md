### Fixed

- **`CDate` and `IsDate` take a text for a date where VB6 does, and only there.** `IsDate("Monday, January 5, 2026")` and `IsDate("2026-01-05T10:30:00")` are False. A time
  zone in the text, `"5/1/2026 10:30 -07:00"`, moved the hour without a word, and raises 13 now. `"99/5/2"`, `"23:05 AM"`, `"10:30 P"` and `"5 Sept 2026"` stopped the program, and
  are dates now. The rules follow the region: `"5. Jan 2026"` is a date in Germany, `"17 32"` a time in Finland, `"R8/1/5"` a date in Japan. In Spain
  `"5 de enero de 2026"` is none, as in VB6. A day of the week in Windows' short date changes nothing in how a text is read.

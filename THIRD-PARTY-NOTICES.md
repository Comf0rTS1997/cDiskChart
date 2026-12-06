cDiskChart is licensed under the MIT License; see LICENSE. It has no third-party package references of its own. It runs on .NET and Windows Presentation Foundation (WPF), and this file lists the third-party software that ships with it, with the notices those licenses require.

## Distributed with the app

### .NET runtime and application host

cDiskChart.exe is the .NET application host. A self-contained build also bundles the .NET 10 runtime.

- License: MIT
- Source: https://github.com/dotnet/runtime

The MIT License (MIT)

Copyright (c) .NET Foundation and Contributors

All rights reserved.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

### Windows Presentation Foundation (WPF)

The user interface framework, including the Fluent theme that gives cDiskChart its Windows 11 look. A self-contained build bundles it.

- License: MIT
- Source: https://github.com/dotnet/wpf

The MIT License (MIT)

Copyright (c) .NET Foundation and Contributors

All rights reserved.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

### WPF UI

Most styles of WPF's Fluent theme come from WPF UI and carry its copyright notice.

- License: MIT
- Source: https://github.com/lepoco/wpfui

MIT License

Copyright (C) Leszek Pomianowski and WPF UI Contributors. All Rights Reserved.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

### Microsoft XAML for WinUI

Several of those Fluent styles are based on the XAML of WinUI and carry its copyright notice as well.

- License: MIT
- Source: https://github.com/microsoft/microsoft-ui-xaml

MIT License

Copyright (c) Microsoft Corporation. All rights reserved.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE

### Components inside .NET and WPF

.NET and WPF in turn contain third-party components, such as zlib, Brotli and the Unicode data tables. A self-contained build ships them too; the .NET Foundation publishes their notices here:

- https://github.com/dotnet/runtime/blob/release/10.0/THIRD-PARTY-NOTICES.TXT
- https://github.com/dotnet/wpf/blob/release/10.0/THIRD-PARTY-NOTICES.TXT

## Development and test only (not distributed)

These are used to build and test cDiskChart. None of them ships with the app.

- xunit 2.9.3 (Apache-2.0). Copyright (C) .NET Foundation. https://github.com/xunit/xunit
- xunit.runner.visualstudio 2.8.2 (Apache-2.0). Copyright (C) .NET Foundation. https://github.com/xunit/visualstudio.xunit
- Microsoft.NET.Test.Sdk 17.11.1 (MIT). © Microsoft Corporation. All rights reserved. https://github.com/microsoft/vstest
- The packages these pull in for the test run, such as xunit.core, xunit.assert, xunit.analyzers and the Microsoft.TestPlatform packages.
- tools/AppIconGenerator, which renders the app icon and logo from the art/ masters with the installed Microsoft Edge; it has no package references, and the artwork is part of cDiskChart.

## Fonts

cDiskChart draws its text in Segoe UI Variable and its icons in Segoe Fluent Icons (Segoe UI and Segoe MDL2 Assets on systems without them). These fonts come with Windows; the app only refers to them by name and does not include or redistribute any font files.

# Third-party files

| File | From | Licence |
|---|---|---|
| `lib/Microsoft.Management.Deployment.winmd` | [Windows Package Manager (winget)](https://github.com/microsoft/winget-cli), copied from version 1.30.320 | MIT, below |

This file describes winget's API, so that the compiler and Windows know how to call it. It contains no program code. winget itself is not included: Sorted uses the copy already on your PC.

The website in `site` uses two fonts, Inter and JetBrains Mono, cut down to the characters it needs. They are under the SIL Open Font License, in [site/fonts/LICENCE.txt](site/fonts/LICENCE.txt), and aren't part of the app.

The installer is made with [Inno Setup](https://jrsoftware.org/isinfo.php), copyright Jordan Russell and Martijn Laan, under the [Inno Setup License](https://jrsoftware.org/files/is/license.txt).

## winget-cli licence

```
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
```

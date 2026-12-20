# Deployment package

`RobertsRadio-0.1.0.apk` is the Release build of the supported `net10.0-android` target.

- Package: `com.bdaniel7.robertsradio`
- Version: `0.1.0` (version code `1`)
- Min SDK: 23 (Android 6.0)
- Target SDK: 36
- Signed with the standard Android debug certificate (`CN=Android Debug`) so it can be sideloaded with `adb`.
- Size: 11,126,199 bytes
- SHA-256: `12DC874E820571E1160E1470B2CFD19E379D7B17C97C53D152EAF52D28C15135`

## Install

With the device connected and USB debugging enabled:

```powershell
adb install -r .\deploy\RobertsRadio-0.1.0.apk
```

If a different signed build is already installed, uninstall first:

```powershell
adb uninstall com.bdaniel7.robertsradio
adb install .\deploy\RobertsRadio-0.1.0.apk
```

The phone and Roberts 93i must be on the same LAN. Default radio address/PIN are `10.0.0.36` /
`1234`.

## Rebuild

```powershell
dotnet publish .\src\RobertsRadio.Android\RobertsRadio.Android.csproj -c Release -f net10.0-android -p:JavaSdkDirectory="C:\Program Files\Microsoft\jdk-21.0.13.102-hotspot" -v minimal
Copy-Item -Force .\src\RobertsRadio.Android\bin\Release\net10.0-android\publish\com.bdaniel7.robertsradio-Signed.apk .\deploy\RobertsRadio-0.1.0.apk
```

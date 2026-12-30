# Sound for iPhones and iPads

Wwise 2019.2 has its iOS engine as static libraries, but the Unity integration installed for the desktops brings no iOS part. Its Mac wrapper has the same
functions, so `build.py` compiles that for iOS and packs it with the SDK's libraries into one archive; the C# files are your integration's Mac ones for
`UNITY_IOS`, calling into the app itself.

    python3 -I native/ios_sound/build.py --sdk <Wwise2019.2.5.7349/SDK> --integration <Wwise/AkSoundEngine>
            --api <Assets/Wwise/Deployment/API> --out <folder>

`--integration` is the folder from your own `WwiseUnityIntegration_Mac_Src.zip`. It needs clang and LLVM's libtool, no Apple SDK. The result goes to
`product.py --ios-sound <folder>`. Nothing of Audiokinetic's is changed or committed, and the result may not be.

Checked: every function the C# side names is there, and the C# side compiles for iOS. **It has not played on a phone yet.**

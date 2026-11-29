# HelloAgent

The `hello.say.v1` callback takes a name, reports one progress update, and returns a greeting. Its [implementation](src/HelloAgent/HelloAgent.cs) uses the SDK project in this checkout.

From this sample directory, run the tests and the in-memory callback:

```powershell
dotnet test HelloAgent.slnx
dotnet run --project src/HelloAgent -- --self-test
```

The self-test supplies `C-Sweet` as the name and prints a result containing `Hello, C-Sweet!`. To review the permissions used when the sample is installed, see its [manifest](csweet-plugin.json). It also declares shared delegation, tracking, messaging, and attention behavior. Its web access mode is `None`.

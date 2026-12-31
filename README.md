# Mxui.Composition

[Mxui](https://github.com/MicroSugarDeveloperOrg/mxui) 的组合层，接口与 **Prism 8** 同形：Dialog、Region Navigation、Module、DI、EventAggregator、View↔ViewModel。
适用于从 WPF + Prism 8 迁移对话框、区域导航、模块、依赖注入和事件聚合的 Mxui 应用。

- 从 `1.0.0-rc.3` 起与 Mxui 用同一个版本号，请选相同的版本。安装 `Mxui.Composition` 使用纯组合服务，安装 `Mxui.Composition.Mxui` 接入 Mxui 窗口。所有平台都用这两个包，没有平台包。
- 全部可裁剪 / NativeAOT（`IsAotCompatible=true`，分析器警告当错误）；不做程序集扫描、不按命名约定找 ViewModel。
- DI 底层是 `Microsoft.Extensions.DependencyInjection`。

## 项目

| 项目 | 内容 |
| --- | --- |
| `src/MicroSugar.Mxui.Composition` | 核心层，与 UI 无关（net10.0）：`Ioc`、`Modularity`、`Events`、`Services.Dialogs`、`Regions`、`Mvvm`、`Commands`、`CompositionBootstrapper` |
| `src/MicroSugar.Mxui.Composition.Mxui` | mxui 适配层：`OverlayDialogWindow`（场景内模态层）、`NativeDialogWindow`（独立原生窗口）、`ContentControlRegionAdapter`、`ViewModelLocator.AutoWireViewModel`、`CompositionApplication`（对应 `PrismApplication`） |
| `tests/…Tests` | 核心层单测（MSTest）：DI、模块、事件、对话框、导航、参数、命令 |
| `tests/…Mxui.Tests` | 适配层单测（无窗口的 `DrawingScene`）：overlay 打开 / 关闭 / Esc / 关闭按钮否决、原生窗口在单窗口平台的回退、ContentControl 区域切换与复用 |
| `tests/Composition.AotSmoke` | NativeAOT 冒烟（控制台，`PublishAot` + `TrimMode=full`）：启动流程、模块、DI、事件、两种对话框、导航、AutoWire；发布 0 个裁剪 / AOT 警告 |
| `samples/CompositionSample` | 最小示例（`dotnet new mxui.single` 生成，WinForms 验证）：壳窗口 + 2 个导航页 + 1 个对话框（两种呈现）+ 1 个模块 + 1 个事件 |

命名空间与 Prism 一一对应，类型名不变：`Prism.Ioc` → `MicroSugar.Mxui.Composition.Ioc`，`Prism.Services.Dialogs` → `MicroSugar.Mxui.Composition.Services.Dialogs`，`Prism.Regions` → `…Regions`，`Prism.Modularity` → `…Modularity`，`Prism.Events` → `…Events`，`Prism.Mvvm` → `…Mvvm`，`Prism.Commands` → `…Commands`。

## 最小用法

安装 `Mxui.Composition` 与 `Mxui.Composition.Mxui`，用 `RegisterDialog<TView, TViewModel>` 注册对话框，再从视图模型请求打开。

```csharp
using MicroSugar.Mxui.Composition.Services.Dialogs;

var result = await dialogService.ShowDialogAsync("Confirm", new DialogParameters());
if (result.Result == ButtonResult.OK)
{
    ApplyChanges();
}
```

## 构建与测试

```powershell
dotnet build Mxui.Composition.slnx
dotnet test tests/MicroSugar.Mxui.Composition.Tests
dotnet test tests/MicroSugar.Mxui.Composition.Mxui.Tests
dotnet run --project samples/CompositionSample/CompositionSample.csproj -p:MxuiPlatform=WinForms
```

示例程序其他平台：`-p:MxuiPlatform=WinUI`、`GTK3`、`GTK4`、`macOS`（需要 macos workload，并在 Mac 上运行）。Windows 上运行 GTK3 需要把 `%LOCALAPPDATA%\Gtk\3.24.24` 加进 PATH。

示例的自测模式：设置环境变量 `MXUI_COMPOSITION_SELFTEST=<日志路径>` 后启动，会依次执行导航、overlay 对话框、原生窗口对话框、`ShowDialogAsync`、`ShowDialogBlocking`（仅限有嵌套循环的桌面平台），把结果写进日志后退出。另设 `MXUI_COMPOSITION_SELFTEST_EXIT=1` 时，在阻塞对话框打开期间关闭所有窗口，检查应用仍能正常退出。

NativeAOT 冒烟（链接器需要 `vswhere.exe` 在 PATH 里，即 `C:\Program Files (x86)\Microsoft Visual Studio\Installer`）：

```powershell
dotnet publish tests/Composition.AotSmoke -c Release -r win-x64
.\binary\Composition.AotSmoke\Release\net10.0\win-x64\publish\Composition.AotSmoke.exe
```

WinForms 宿主本身不能裁剪（.NET 的 NETSDK1175），所以 AOT 用控制台冒烟工程验证；示例程序在 WinForms 上以普通 JIT 方式运行。

## 两种对话框

| `windowName` | 呈现 | `ShowDialog` 是否阻塞 | 平台 |
| --- | --- | --- | --- |
| `DialogWindowNames.Overlay`（默认） | 当前窗口场景内的模态层（`DrawingOverlayPopup`，带遮罩） | 否：立即返回，关闭时回调 | 全部 |
| `DialogWindowNames.Native` | 独立原生窗口，归属于当前窗口、居中、按内容定尺寸 | **是**：关闭后才返回（回退到 overlay 时不阻塞） | 桌面；iOS / Android / Wasm 只有一个窗口，自动回退到 overlay |

原生窗口对话框在 WinForms、WinUI、GTK3、GTK4 和 macOS 上行为相同，不需要注册，也不需要平台包：

- 归属于当前窗口，打开期间应用的其他窗口都不能操作，点它们会激活对话框，标题栏也不能关闭它们。
- `ShowDialog` 等对话框关闭后才返回，等待期间界面照常响应，与 WPF 和 Prism 相同。
- `ShowDialogAsync` 不阻塞调用方，所有平台都能用，**新代码优先用它**。
- 正在绘制一帧时不能开始等待，`ShowDialog` 会抛 `InvalidOperationException`；改用 `ShowDialogAsync`，或用 `dispatcher.Post` 推迟。

想换成自己的呈现方式，实现 `INativeDialogPresenter` 并设置 `MxuiDialogOptions.NativeDialogPresenter`。

### 从 preview.6 升级

1. 删掉 `Mxui.Composition.WinForms`、`.WinUI`、`.GTK`、`.GTK4`、`.macOS` 的包引用。这五个包不再提供。
2. 删掉 `Use…NativeDialogs()` 调用。原生对话框不需要注册。

其余代码不用改，但要留意后面的行为变化。直接用过平台包里其他成员的，按下表改：

| 以前 | 现在 |
| --- | --- |
| `UseWinFormsNativeDialogs()`、`UseWinUINativeDialogs()`、`UseGtkNativeDialogs()`、`UseGtk4NativeDialogs()`、`UseMacOSNativeDialogs()` | 删除 |
| `WinFormsNativeDialogPresenter`、`WinUINativeDialogPresenter`、`GtkNativeDialogPresenter`、`Gtk4NativeDialogPresenter`、`MacOSNativeDialogPresenter`（创建或派生） | `NativeDialogPresenter`，`Show`、`OnClosed`、`BlocksUntilClosed` 都在这里重写 |
| `WinUINativeDialogPresenter.GetWindowHandle(window)` | 引用 `Mxui.WinUI`，`window.GetPlatformWindow()` 取得 WinUI 窗口（没有时为 null），再传给 `WinRT.Interop.WindowNative.GetWindowHandle` |

行为有三处变化：

- **WinUI、GTK4 和 macOS 上，`ShowDialog` 以前立即返回，现在等关闭后才返回。** 依赖“立即返回”的代码改用 `ShowDialogAsync`。
- WinUI 和 macOS 上，模态对话框以前只禁用归属窗口，现在禁用应用的全部窗口。
- GTK4 上，`ShowDialogBlocking` 以前拒绝 overlay 对话框，现在允许。要保留以前的行为，设置 `MxuiDialogOptions.AllowBlockingOverlay = false`。

选择顺序：`ShowDialog(name, parameters, callback, windowName)` 的参数 → 注册时 `RegisterDialog<TView, TViewModel>(name, windowName)` 指定的 → `MxuiDialogOptions.DefaultWindowName`。
自定义外壳（例如应用自己的 `MessageBoxDialog`）：从 `OverlayDialogWindow` 或 `NativeDialogWindow` 派生，重写 `CreatePopup()` / `CreateWindow()`，再 `RegisterDialogWindow<T>("MessageBoxDialog")`。

独立窗口的 `NativeDialogWindow.ContentPadding` 默认每侧 24 DIP。可在自定义对话框窗口的构造函数中设置，例如 `ContentPadding = new Thickness(16, 12)`。宽度先使用视图的 `Width`。未设置时按内容的自然宽度（不限宽度测得的期望宽度）定宽，窗口与所在屏幕工作区的左右边缘合计保留 80 DIP。**自动宽度以 `MxuiDialogOptions.DefaultDialogWidth`（默认 520）为下限**：内容比它窄的对话框仍取 520，不随内容变窄。这是与 WPF `SizeToContent` 的一处有意差异，避免现有对话框突然变窄。overlay 对话框按同一规则定宽，上限为视口宽度减 80。内容变化后重新适配时，宽度和高度都会重新计算。未设置高度时使用内容在该宽度下的期望高度和 `MinimumHeight`。视图的 `MinWidth`、`MaxWidth`、`MinHeight`、`MaxHeight` 约束视图大小，留白和原生边框在外侧计入。
Esc、主题关闭按钮、原生窗口标题栏的关闭按钮都会先询问 `IDialogAware.CanCloseDialog()`。

**overlay 对话框在窗口失焦时保持打开**（与 WPF 相同）：mxui 0.1.0-preview.1 在窗口失焦时会关掉场景里所有 popup（包括模态的），`OverlayDialogWindow` 发现这种“没经过 Closing 的关闭”后会把对话框放回去（不抢焦点，关闭流程还没退出时稍后重试，窗口没了才算真正关闭）。Mxui Preview.2 已修正失焦规则（失焦只关可 light-dismiss 的 popup）。为了兼容 Preview.1，本库仍保留放回的处理。

需要“等对话框关闭再往下走”的代码，在 mxui 上改用 `await dialogService.ShowDialogAsync(name, parameters, windowName)`（所有平台都正确）。

需要异步确认关闭时，由对话框 ViewModel 或视图实现新增的 `IDialogAwareAsync`，在 `ValueTask<bool> CanCloseDialogAsync()` 内等待确认框。实现该接口后，关闭按钮、Esc 和 `RequestClose` 统一等待异步确认。确认期间若又收到带结果的 `RequestClose`，只保留最后一个结果。确认通过时用该结果关闭；拒绝或确认失败时窗口保持打开，若有新请求则为它重新确认一次。确认失败会记录诊断。普通 `IDialogAware` 继续用同步的 `CanCloseDialog()`。使用自定义宿主时，须在 UI 线程调用对话框服务，并提供会向该线程排队的 `SynchronizationContext`。

把 WPF 中“回调写标志、`ShowDialog` 返回后读取”的逻辑改为读取 `await ShowDialogAsync` 的结果。UI 线程上的 `.Wait()`、`.Result` 和 `.GetAwaiter().GetResult()` 会阻塞关闭动作本身。

需要保留同步写法、又想在不支持的平台上得到明确错误时，调用 `dialogService.ShowDialogBlocking(name, parameters, callback, windowName)`。关闭回调先于方法返回。桌面平台都支持，overlay 和原生窗口都可以。iOS、Android 和 Wasm 不能在事件里处理消息，会抛出 `NotSupportedException`，这些平台用 `ShowDialogAsync`。

## 与 Prism 8 的差异（迁移时要注意）

1. **`ShowDialog` 默认不阻塞**：默认呈现方式是 overlay，它立即返回；桌面平台上的原生窗口才等关闭后返回。依赖“`ShowDialog` 返回时回调已执行”的代码要改成 `ShowDialogAsync`。
2. **模块类型提前注册**：Microsoft DI 建好后不能再注册，所以所有模块（包括 `OnDemand`）的 `RegisterTypes` 都在容器构建前执行；`OnInitialized` 仍按 `WhenAvailable` / `LoadModule` 的时机执行。模块需要无参构造（`AddModule<T>()` 带 `new()` 约束）。
3. **未注册的具体类**：Unity 会自动构造，M.E.DI 不会。`ServiceCollectionContainerExtension.AllowUnregisteredConcreteTypes`（默认 true）保留 Unity 的行为。
4. **ViewModel 定位没有命名约定**：`AutoWireViewModel` 只查显式登记（`RegisterDialog<TView, TVM>` / `RegisterForNavigation<TView, TVM>` / `ViewModelLocationProvider.Register<TView, TVM>()`）。
5. **`RequestNavigate` 到不存在的区域**：与 Prism 一样不抛异常、`Result == false`，这里另外在 `Error` 里写明了区域名。
6. **事件弱引用**用 `ConditionalWeakTable` 实现（Prism 用反射重建委托，AOT 下不可靠）；语义相同：只被委托引用的闭包会被回收，需要时用 `keepSubscriberReferenceAlive: true`。
7. **`DelegateCommand` / `BindableBase`** 只是兼容用的最小实现，没有 `ObservesProperty` / `ObservesCanExecute`。
8. 区域名：C# 里 `RegionManager.SetRegionName(control, "MainRegion")`；也可用附加属性 `RegionManagerProperties.RegionNameProperty`。

**v1 未实现**：WPF 适配层、Navigation Journal、ItemsControl 类区域、区域作用域（scoped region manager）、`IContainerProvider.CreateScope`。

## 与 Prism 8 API 对照

| Prism 8 | 本库 |
| --- | --- |
| `IContainerRegistry` / `IContainerProvider` / `IContainerExtension` / `ContainerLocator` | 同名；`Register`、`RegisterSingleton`、`RegisterInstance`、`RegisterMany`、`RegisterManySingleton`、`RegisterScoped`、具名注册（keyed services）、`IsRegistered`、`Resolve`（含参数覆盖） |
| `RegisterDialog<TView, TVM>(name)`、`RegisterDialogWindow<T>(name)`、`RegisterForNavigation<TView, TVM>(name)` | 同名（扩展方法，`Ioc` 命名空间）；`RegisterDialog` 另有 `(name, windowName)` 重载 |
| `IDialogService`、`IDialogAware`、`DialogParameters`、`IDialogResult`/`DialogResult`、`ButtonResult`、`IDialogWindow` | 同名；`IDialogWindow` 不含 WPF 类型；扩展 `ShowDialogAsync` / `ShowAsync`，新增 `IDialogAwareAsync` 和 `ShowDialogBlocking`，自定义窗口可实现 `IBlockingDialogWindow` |
| `IRegionManager`、`IRegion`、`RegionManager.SetRegionName`、`RegisterViewWithRegion`、`RequestNavigate`（8 个重载）、`AddToRegion` | 同名；新增 `RequestNavigateAsync` |
| `INavigationAware`、`IConfirmNavigationRequest`、`NavigationContext`、`NavigationParameters`、`NavigationResult`、`IRegionMemberLifetime` | 同名 |
| `RegionAdapterBase<T>`、`RegionAdapterMappings`、`SingleActiveRegion`、`AllActiveRegion` | 同名；`ContentRegionAdapterBase<T>` 是与 UI 无关的 ContentControl 逻辑 |
| `IModule`、`IModuleCatalog.AddModule<T>()`、`InitializationMode`、`IModuleManager.LoadModule` | 同名 |
| `IEventAggregator`、`PubSubEvent<T>`、`ThreadOption`、`SubscriptionToken` | 同名；UI 线程用 mxui Dispatcher 的 `SynchronizationContext` |
| `ViewModelLocator.AutoWireViewModel`、`ViewModelLocationProvider` | 同名（显式登记） |
| `BindableBase`、`DelegateCommand(<T>)` | 同名（最小实现） |
| `PrismApplication`（`RegisterTypes`、`ConfigureModuleCatalog`、`CreateShell`、`OnInitialized`） | `CompositionApplication`（同名重写点，另有 `ConfigureDialogs`） |

### 导航离开确认

活动视图和 ViewModel 都可以实现 `IConfirmNavigationRequest`。组件按视图、ViewModel 的顺序询问，任一方调用 `continuationCallback(false)` 都会取消导航。当前视图继续显示，`OnNavigatedFrom` 不执行，`RequestNavigateAsync` 返回 `Result == false`。回调可以在确认框关闭后再调用。确认期间，同一 Region 的后续导航请求返回失败，不会再弹一个确认框。调用方应在 UI 线程发起导航；有同步上下文时，组件会在原上下文继续导航。

## 依赖的 Mxui 版本

- **日常开发**：直接构建和测试，默认从 NuGet 还原 `Directory.Build.props` 中登记的 Mxui 版本。本库与 Mxui 用同一个版本号，每次发布一起更新。
- **与 Mxui 的源码一起验证**：运行 `pwsh ./scripts/test-mxui-source.ps1 -MxuiSourceRoot <mxui 目录> -Platform WinForms`。也可在单条 `dotnet build` 或 `dotnet test` 中传 `-p:MxuiSourceRoot=<mxui 目录>`，或设置 `MXUI_SOURCE_ROOT`。只在显式指定路径时切换源码。示例的样式编译由 Mxui SDK 调用同一检出的编译器。
- **打包**：用 `dotnet pack <项目> -c Release -p:Version=<本库版本> -p:MxuiVersion=<Mxui 版本> -p:RestoreSources=<NuGet 源>`。打包后核对 `.nuspec` 中的 Mxui 依赖，无需改项目文件。

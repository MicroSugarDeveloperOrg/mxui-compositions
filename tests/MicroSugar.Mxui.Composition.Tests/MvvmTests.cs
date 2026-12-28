using System.Windows.Input;
using MicroSugar.Mxui.Composition.Commands;
using MicroSugar.Mxui.Composition.Mvvm;
using MicroSugar.Mxui.Composition.Services.Dialogs;

namespace MicroSugar.Mxui.Composition.Tests;

public sealed class Person : BindableBase
{
    private string? _name;
    public string? Name { get => _name; set => SetProperty(ref _name, value); }
}

[TestClass]
public sealed class MvvmTests : CompositionTestBase
{
    [TestMethod]
    public void BindableBaseRaisesOnlyOnChange()
    {
        var person = new Person();
        var raised = new List<string?>();
        person.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        person.Name = "a";
        person.Name = "a";
        person.Name = "b";
        CollectionAssert.AreEqual(new[] { "Name", "Name" }, raised);
    }

    [TestMethod]
    public void DelegateCommandsExecuteAndQueryCanExecute()
    {
        var enabled = false;
        var runs = 0;
        var command = new DelegateCommand(() => runs++, () => enabled);
        ICommand asInterface = command;
        var changed = 0;
        asInterface.CanExecuteChanged += (_, _) => changed++;

        Assert.IsFalse(asInterface.CanExecute(null));
        enabled = true;
        command.RaiseCanExecuteChanged();
        Assert.AreEqual(1, changed);
        asInterface.Execute(null);
        Assert.AreEqual(1, runs);

        string? received = null;
        ICommand typed = new DelegateCommand<string>(v => received = v, v => v != "no");
        Assert.IsFalse(typed.CanExecute("no"));
        typed.Execute("yes");
        Assert.AreEqual("yes", received);

        object? any = null;
        ICommand objectCommand = new DelegateCommand<object>(v => any = v);
        objectCommand.Execute(3);
        Assert.AreEqual(3, any);
    }

    [TestMethod]
    public void ParametersConvertAndParseQueries()
    {
        var parameters = new DialogParameters("?id=12&mode=OK&name=a%20b&tag=x&tag=y");
        Assert.AreEqual(12, parameters.GetValue<int>("id"));
        Assert.AreEqual(ButtonResult.OK, parameters.GetValue<ButtonResult>("mode"));
        Assert.AreEqual("a b", parameters.GetValue<string>("name"));
        CollectionAssert.AreEqual(new[] { "x", "y" }, parameters.GetValues<string>("tag").ToArray());
        Assert.IsTrue(parameters.TryGetValue<int>("id", out var id) && id == 12);
        Assert.IsFalse(parameters.TryGetValue<int>("name", out _));
        Assert.IsFalse(parameters.TryGetValue<int>("missing", out _));
        Assert.AreEqual(0, parameters.GetValue<int>("missing"));
        Assert.IsTrue(parameters.ContainsKey("tag"));
        Assert.AreEqual(5, parameters.Count);
        Assert.AreEqual("12", parameters["id"]);
    }
}

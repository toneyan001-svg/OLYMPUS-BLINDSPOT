using System;
using System.Xml;
using Olympus;

class ParserTest {
    static int count=0;
    static void Check(bool condition) {
        if(!condition)throw new Exception("Parser assertion "+(count+1)+" failed");
        count++;
    }
    static Row Read(int code,string fields) {
        string xml="<Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><System>"+
          "<EventID>"+code+"</EventID><TimeCreated SystemTime='2026-01-01T07:45:00.1270000+04:00'/>"+
          "<EventRecordID>42</EventRecordID></System><EventData>"+fields+"</EventData></Event>";
        return Events.Parse(xml,"Security","PC-03");
    }
    static void Main() {
        var row=Read(4624,"<Data Name='LogonType'>10</Data><Data Name='TargetUserName'>alex</Data>"+
            "<Data Name='TargetDomainName'>LAB</Data><Data Name='IpAddress'>192.0.2.10</Data>");
        Check(row.kind=="remote" && row.source=="192.0.2.10" && row.account=="LAB\\alex");
        Check(row.time=="2026-01-01T03:45:00.127Z" && row.record=="42");
        Check(Read(4624,"<Data Name='LogonType'>5</Data>")==null);
        Check(Read(4625,"").kind=="failed");
        Check(Read(5001,"").kind=="protection");
        Check(Read(6416,"<Data Name='DeviceId'>USBSTOR\\Disk</Data>").kind=="usb");
        Check(Read(6416,"<Data Name='DeviceId'>PCI</Data>")==null);
        Check(Read(4663,"<Data Name='ObjectType'>Key</Data>")==null);
        Check(Read(4663,"<Data Name='ObjectType'>File</Data><Data Name='ObjectName'>D:\\test.txt</Data>").detail=="D:\\test.txt");
        Check(Read(4688,"<Data Name='NewProcessName'>test.exe</Data><Data Name='CommandLine'>secret</Data>").detail=="test.exe");
        Check(Read(3,"<Data Name='DestinationIp'>192.0.2.4</Data>").dest=="192.0.2.4");
        Check(Read(9999,"")==null);
        var login=Read(4624,"<Data Name='LogonType'>10</Data><Data Name='SubjectLogonId'>0x3e7</Data>"+
            "<Data Name='TargetLogonId'>0x000AbC</Data><Data Name='IpPort'>51209</Data>");
        Check(login.logon=="0xabc"&&login.sourcePort=="51209"&&!login.outboundTcp);
        var creator=Read(4688,"<Data Name='SubjectLogonId'>0xAbC</Data><Data Name='TargetLogonId'>0xFE</Data>");
        Check(creator.logon==login.logon);
        Check(Read(4663,"<Data Name='ObjectType'>File</Data><Data Name='SubjectLogonId'>0xabc</Data>").logon==login.logon);
        Check(Read(4625,"<Data Name='TargetLogonId'>0xABC</Data>").logon=="");
        Check(Read(4624,"<Data Name='LogonType'>3</Data><Data Name='TargetLogonId'>0x0</Data><Data Name='IpPort'>0</Data>").logon=="");
        var conn=Read(3,"<Data Name='Initiated'>true</Data><Data Name='Protocol'>TCP</Data><Data Name='SourcePort'>56712</Data>");
        Check(conn.outboundTcp&&conn.sourcePort=="56712");
        Check(!Read(3,"<Data Name='Protocol'>tcp</Data>").outboundTcp);
        Check(!Read(3,"<Data Name='Initiated'>true</Data><Data Name='Protocol'>udp</Data>").outboundTcp);
        foreach(var id in new[]{"0x","0x0","0x-5","0xfffffffffffffffff","secret","0xA 0"})Check(Events.Logon(id)=="");
        foreach(var port in new[]{"0","-1","65536","aliased"})Check(Events.Port(port)=="");
        bool rejected=false;
        try { Events.Parse("<!DOCTYPE a [<!ENTITY x 'a'>]><a>&x;</a>","System","lab"); }
        catch(XmlException){rejected=true;}
        Check(rejected);
        Console.WriteLine("Parser assertions passed: "+count);
    }
}

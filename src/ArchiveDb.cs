using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Olympus {
    // Small adapter for the Windows inbox SQLite library. SQL is constant.
    // Only integer parameters and copied blobs cross the native boundary.
    internal sealed class ArchiveDb : IDisposable {
        const string Lib="winsqlite3.dll";
        IntPtr handle;
        [DllImport(Lib,ExactSpelling=true,CharSet=CharSet.Unicode)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int sqlite3_open16(string path,out IntPtr db);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] [DllImport(Lib)] static extern int sqlite3_close_v2(IntPtr db);
        [DllImport(Lib,ExactSpelling=true,CharSet=CharSet.Unicode)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int sqlite3_prepare16_v2(IntPtr db,string sql,int bytes,out IntPtr statement,IntPtr tail);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] [DllImport(Lib)] static extern int sqlite3_step(IntPtr stmt);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] [DllImport(Lib)] static extern int sqlite3_reset(IntPtr stmt);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] [DllImport(Lib)] static extern int sqlite3_finalize(IntPtr stmt);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] [DllImport(Lib)] static extern int sqlite3_bind_int64(IntPtr stmt,int pos,long value);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] [DllImport(Lib)] static extern int sqlite3_bind_blob(IntPtr stmt,int pos,byte[] value,int size,IntPtr lifetime);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] [DllImport(Lib)] static extern long sqlite3_column_int64(IntPtr stmt,int col);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] [DllImport(Lib)] static extern IntPtr sqlite3_column_blob(IntPtr stmt,int col);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] [DllImport(Lib)] static extern int sqlite3_column_bytes(IntPtr stmt,int col);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] [DllImport(Lib)] static extern int sqlite3_changes(IntPtr db);

        static void Check(int code){
            if(code!=0)throw new IOException("Archive SQLite status "+code);
        }
        internal ArchiveDb(string path){
            try {
                Check(sqlite3_open16(path,out handle));
                Run("PRAGMA foreign_keys=ON");
                Run("PRAGMA trusted_schema=OFF");
                Run("PRAGMA secure_delete=ON");
                Run("PRAGMA temp_store=MEMORY");
                Run("PRAGMA synchronous=FULL");
            } catch {Dispose();throw;}
        }
        public void Dispose(){
            if(handle!=IntPtr.Zero)sqlite3_close_v2(handle);
            handle=IntPtr.Zero;
        }
        internal sealed class Statement:IDisposable {
            IntPtr stmt;
            readonly ArchiveDb owner;
            internal Statement(ArchiveDb db,string sql){
                owner=db;
                Check(sqlite3_prepare16_v2(db.handle,sql,-1,out stmt,IntPtr.Zero));
            }
            internal void Bind(params object[] args){
                Check(sqlite3_reset(stmt));
                for(int i=0;i<args.Length;i++){
                    var blob=args[i] as byte[];
                    if(blob==null)Check(sqlite3_bind_int64(stmt,i+1,Convert.ToInt64(args[i])));
                    else Check(sqlite3_bind_blob(stmt,i+1,blob,blob.Length,new IntPtr(-1)));
                }
            }
            internal bool Next(){
                int code=sqlite3_step(stmt);
                if(code==100)return true;
                if(code!=101)Check(code);
                return false;
            }
            internal int Execute(params object[] args){
                Bind(args);
                while(Next()){}
                return sqlite3_changes(owner.handle);
            }
            internal long Number(int col=0){return sqlite3_column_int64(stmt,col);}
            internal byte[] Blob(int col){
                var ptr=sqlite3_column_blob(stmt,col);
                int size=sqlite3_column_bytes(stmt,col);
                if(ptr==IntPtr.Zero||size<=0||size>8*1024*1024)throw new InvalidDataException();
                byte[] bytes=new byte[size];
                Marshal.Copy(ptr,bytes,0,size);
                return bytes;
            }
            public void Dispose(){
                if(stmt!=IntPtr.Zero)sqlite3_finalize(stmt);
                stmt=IntPtr.Zero;
            }
        }
        internal Statement Prepare(string sql){return new Statement(this,sql);}
        internal void Run(string sql,params object[] args){
            using(var s=Prepare(sql))s.Execute(args);
        }
        internal long Scalar(string sql){
            using(var s=Prepare(sql)){
                if(!s.Next())throw new InvalidDataException();
                return s.Number();
            }
        }
    }
}

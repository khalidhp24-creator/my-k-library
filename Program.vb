Imports System
Imports System.Data
Imports System.Data.OleDb
Imports System.Drawing
Imports System.Windows.Forms
Imports System.IO
Imports System.Net
Imports System.Text
Imports System.Collections.Generic
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Diagnostics
Imports System.Security.Cryptography
Imports System.IO.Compression
Imports Microsoft.VisualBasic

' ======================================================================
' MODULE: Program
' Description: The main entry point of the VB.NET WinForms application.
' It initializes visual styling, checks connection, and runs MainForm.
' ======================================================================
Public Module Program
    Public SessionUser As String = ""
    Public SessionRole As String = ""
    Public BaseFontSize As Single = 10.0F
    Public connString As String = ""
    Public currentLibrary As String = "Default Library"
    Public IsLocked As Boolean = True
    Public TouchMode As Boolean = False
    Public AppPassword As String = "admin123"
    Public LogoutRequested As Boolean = False
    
    Public Const SUPABASE_URL As String = "https://kgvopwljwpeqkaindqbs.supabase.co"
    Public Const SUPABASE_KEY As String = "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJpc3MiOiJzdXBhYmFzZSIsInJlZiI6Imtndm9wd2xqd3BlcWthaW5kcWJzIiwicm9sZSI6ImFub24iLCJpYXQiOjE3OTI5NjYxMjAsImV4cCI6MjEwODU0MjEyMH0.M1MN2YSrZgCWC__9YOWVXRG34zxE8Wd7GrqnY6g1HHM"
    
    Public listener As HttpListener = Nothing
    
    <STAThread>
    Public Sub Main()
        Try
            ServicePointManager.SecurityProtocol = ServicePointManager.SecurityProtocol Or CType(3072, SecurityProtocolType) Or CType(12288, SecurityProtocolType)
        Catch
            ServicePointManager.SecurityProtocol = ServicePointManager.SecurityProtocol Or CType(3072, SecurityProtocolType)
        End Try
        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)
        
        LoadConnectionSettings()
        InitializeDatabase()
        
        ' Load settings from database
        ThemeManager.SetTheme(GetSetting("AppTheme", "Light Ivory"))
        BaseFontSize = Convert.ToSingle(GetSetting("BaseFontSize", "10.0"))
        TouchMode = (GetSetting("TouchMode", "False") = "True")
        
        ' Start HTTP Server if enabled
        If GetSetting("WebServerEnabled", "True") = "True" Then
            Task.Run(Sub() StartWebServer())
        End If
        
        Dim showApp As Boolean = True
        While showApp
            LogoutRequested = False
            Using login As New LoginForm()
                If login.ShowDialog() = DialogResult.OK Then
                    SessionUser = login.UserName
                    SessionRole = login.UserRole
                    Application.Run(New MainForm())
                    If Not LogoutRequested Then
                        showApp = False
                    End If
                Else
                    showApp = False
                End If
            End Using
        End While
        
        ' Clean up
        StopWebServer()
    End Sub
    
    Private Sub LoadConnectionSettings()
        Dim configPath As String = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "db_config.txt")
        If File.Exists(configPath) Then
            connString = File.ReadAllText(configPath).Trim()
        Else
            connString = "Provider=Microsoft.Jet.OLEDB.4.0;Data Source=Library.mdb;Jet OLEDB:Database Password=dbpass;"
            File.WriteAllText(configPath, connString)
        End If
    End Sub
    
    Public Sub InitializeDatabase()
        If String.IsNullOrEmpty(connString) Then Return
        Try
            Using conn As New OleDbConnection(connString)
                conn.Open()
                ' Ensure Libraries table structure exists
                Try
                    Dim cmd As New OleDbCommand("CREATE TABLE Libraries (LibName VARCHAR(255) PRIMARY KEY)", conn)
                    cmd.ExecuteNonQuery()
                Catch
                End Try

                ' Ensure Books table has LibraryName sorting
                Try
                    Dim cmd As New OleDbCommand("ALTER TABLE Books ADD COLUMN LibraryName VARCHAR(255)", conn)
                    cmd.ExecuteNonQuery()
                Catch
                End Try

                ' ADD NEW COLUMNS (Including Digital eBook & Link Manager columns)
                Dim newCols As String() = {
                    "[Author2] VARCHAR(255)", "[Author3] VARCHAR(255)", "[Author4] VARCHAR(255)", 
                    "[Author5] VARCHAR(255)", "[Author6] VARCHAR(255)", "[Author7] VARCHAR(255)", 
                    "[Author8] VARCHAR(255)", "[Author9] VARCHAR(255)", "[Author10] VARCHAR(255)", 
                    "[Pages] INTEGER", "[PubYear] INTEGER", "[CoAuthors] VARCHAR(255)", 
                    "[Publisher] VARCHAR(255)", "[ISBN] VARCHAR(50)", "[CopyNum] INTEGER", 
                    "[Series] VARCHAR(255)", "[CoverPath] VARCHAR(255)", "[BackPath] VARCHAR(255)", 
                    "[Genre] VARCHAR(255)", "[Description] MEMO", "[Language] VARCHAR(50)", 
                    "[Weight] VARCHAR(50)", "[Dimensions] VARCHAR(100)", "[LCCN] VARCHAR(50)", 
                    "[OCLC] VARCHAR(50)", "[Subjects] MEMO", "[ScannedPages] MEMO",
                    "[ReadingUrl] VARCHAR(255)", "[IsEBook] BIT",
                    "[BookFormat] VARCHAR(50)", "[FilePath] MEMO", "[FileHash] VARCHAR(100)",
                    "[FileSizeBytes] INTEGER", "[LinkStatus] VARCHAR(50)", "[ExternalUrl] MEMO"
                }
                For Each col In newCols
                    Try
                        Dim cmdCol As New OleDbCommand("ALTER TABLE Books ADD COLUMN " & col, conn)
                        cmdCol.ExecuteNonQuery()
                    Catch
                    End Try
                Next

                ' Backfill defaults for BookFormat and LinkStatus
                Try
                    Dim cmdDef1 As New OleDbCommand("UPDATE Books SET BookFormat = 'Physical' WHERE BookFormat IS NULL OR BookFormat = ''", conn)
                    cmdDef1.ExecuteNonQuery()
                    Dim cmdDef2 As New OleDbCommand("UPDATE Books SET LinkStatus = 'Physical' WHERE LinkStatus IS NULL OR LinkStatus = ''", conn)
                    cmdDef2.ExecuteNonQuery()
                Catch
                End Try

                ' Ensure Settings table exists
                Try
                    Dim cmdS As New OleDbCommand("CREATE TABLE Settings (KeyName VARCHAR(255) PRIMARY KEY, SettingValue VARCHAR(255))", conn)
                    cmdS.ExecuteNonQuery()
                Catch
                End Try

                ' Create BookCategories
                Try
                    Dim cmdCat As New OleDbCommand("CREATE TABLE BookCategories (CatID AUTOINCREMENT PRIMARY KEY, CategoryName VARCHAR(255) UNIQUE)", conn)
                    cmdCat.ExecuteNonQuery()
                Catch
                End Try

                ' Seed Genres
                Dim checkCountCmd As New OleDbCommand("SELECT COUNT(*) FROM BookCategories", conn)
                If Convert.ToInt32(checkCountCmd.ExecuteScalar()) < 10 Then
                    Dim genresList As String() = {
                        "Fiction", "Non-Fiction", "Science", "History", "Biography", "Fantasy", "Mystery", "Philosophy", "Psychology", "Technology",
                        "Art", "Education", "Law", "Medicine", "Social Science", "Political Science", "Religion", "Language", "Literature", "Computers",
                        "Business", "Economics", "Reference", "Sports", "Music", "Cooking", "Travel", "Poetry", "Drama", "Essays"
                    }
                    For Each g In genresList
                        Try
                            Using cmdI As New OleDbCommand("INSERT INTO BookCategories (CategoryName) VALUES (?)", conn)
                                cmdI.Parameters.AddWithValue("?", g)
                                cmdI.ExecuteNonQuery()
                            End Using
                        Catch
                        End Try
                    Next
                End If

                ' Create Users table
                Try
                    Dim cmdUsers As New OleDbCommand("CREATE TABLE Users (UserID AUTOINCREMENT PRIMARY KEY, Username VARCHAR(50) UNIQUE, Password VARCHAR(50), Role VARCHAR(20))", conn)
                    cmdUsers.ExecuteNonQuery()
                    ' Seed Super Admin
                    Dim cmdAdmin As New OleDbCommand("INSERT INTO Users (Username, Password, Role) VALUES ('admin', '2026', 'SuperAdmin')", conn)
                    cmdAdmin.ExecuteNonQuery()
                Catch
                End Try

                ' Audit and lookup fields
                Try
                    Dim cmdAddBy As New OleDbCommand("ALTER TABLE Books ADD COLUMN AddedBy VARCHAR(50)", conn)
                    cmdAddBy.ExecuteNonQuery()
                Catch
                End Try
                Try
                    Dim cmdEditBy As New OleDbCommand("ALTER TABLE Books ADD COLUMN EditedBy VARCHAR(50)", conn)
                    cmdEditBy.ExecuteNonQuery()
                Catch
                End Try
                Try
                    Dim cmdAddCol As New OleDbCommand("ALTER TABLE Books ADD COLUMN CategoryID INTEGER", conn)
                    cmdAddCol.ExecuteNonQuery()
                Catch
                End Try

                ' Seed default library and Digital Library if none exists
                Dim chkLib As New OleDbCommand("SELECT COUNT(*) FROM Libraries", conn)
                If Convert.ToInt32(chkLib.ExecuteScalar()) = 0 Then
                    Dim cmdLib As New OleDbCommand("INSERT INTO Libraries (LibName) VALUES ('Default Library')", conn)
                    cmdLib.ExecuteNonQuery()
                End If
                Try
                    Dim cmdDigLib As New OleDbCommand("INSERT INTO Libraries (LibName) VALUES ('Digital Library')", conn)
                    cmdDigLib.ExecuteNonQuery()
                Catch
                End Try
            End Using
        Catch ex As Exception
            MessageBox.Show("Database Initialization Warning: " & ex.Message)
        End Try
    End Sub
    
    Public Function GetSetting(key As String, defaultVal As String) As String
        Try
            Using conn As New OleDbConnection(connString)
                conn.Open()
                Dim cmd As New OleDbCommand("SELECT SettingValue FROM Settings WHERE KeyName = ?", conn)
                cmd.Parameters.AddWithValue("?", key)
                Dim res = cmd.ExecuteScalar()
                If res IsNot Nothing AndAlso res IsNot DBNull.Value Then
                    Return res.ToString()
                End If
            End Using
        Catch
        End Try
        Return defaultVal
    End Function

    Public Sub SaveSetting(key As String, val As String)
        Try
            Using conn As New OleDbConnection(connString)
                conn.Open()
                Dim cmdU As New OleDbCommand("UPDATE Settings SET SettingValue = ? WHERE KeyName = ?", conn)
                cmdU.Parameters.AddWithValue("?", val)
                cmdU.Parameters.AddWithValue("?", key)
                If cmdU.ExecuteNonQuery() = 0 Then
                    Dim cmdI As New OleDbCommand("INSERT INTO Settings (KeyName, SettingValue) VALUES (?, ?)", conn)
                    cmdI.Parameters.AddWithValue("?", key)
                    cmdI.Parameters.AddWithValue("?", val)
                    cmdI.ExecuteNonQuery()
                End If
            End Using
        Catch
        End Try
    End Sub

    ' Compute fast SHA-256 fingerprint (first 64KB + last 64KB + file length) for instant deduplication & moved-file auto-relinking
    Public Function ComputeFastFileHash(filePath As String) As String
        Try
            Dim fi As New FileInfo(filePath)
            If Not fi.Exists Then Return ""
            Dim len As Long = fi.Length
            Dim chunkSize As Integer = 65536
            Using fs As New FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
                Using sha As SHA256 = SHA256.Create()
                    Using ms As New MemoryStream()
                        Dim sizeBytes As Byte() = BitConverter.GetBytes(len)
                        ms.Write(sizeBytes, 0, sizeBytes.Length)
                        
                        Dim buf(chunkSize - 1) As Byte
                        Dim read1 As Integer = fs.Read(buf, 0, chunkSize)
                        If read1 > 0 Then ms.Write(buf, 0, read1)
                        
                        If len > chunkSize * 2 Then
                            fs.Seek(len - chunkSize, SeekOrigin.Begin)
                            Dim read2 As Integer = fs.Read(buf, 0, chunkSize)
                            If read2 > 0 Then ms.Write(buf, 0, read2)
                        End If
                        
                        Dim hashBytes As Byte() = sha.ComputeHash(ms.ToArray())
                        Dim sb As New StringBuilder()
                        For Each b As Byte In hashBytes
                            sb.Append(b.ToString("x2"))
                        Next
                        Return sb.ToString()
                    End Using
                End Using
            End Using
        Catch
            Return ""
        End Try
    End Function

    Public Function FormatFileSize(bytes As Long) As String
        If bytes <= 0 Then Return "—"
        If bytes < 1024 Then Return bytes & " B"
        If bytes < 1048576 Then Return (bytes / 1024.0).ToString("0.0") & " KB"
        Return (bytes / 1048576.0).ToString("0.00") & " MB"
    End Function

    Public Function GetUniqueDestPath(destDir As String, fileName As String) As String
        Dim candidate As String = Path.Combine(destDir, fileName)
        If Not File.Exists(candidate) Then Return candidate
        Dim baseName As String = Path.GetFileNameWithoutExtension(fileName)
        Dim ext As String = Path.GetExtension(fileName)
        Dim counter As Integer = 2
        While True
            candidate = Path.Combine(destDir, String.Format("{0} ({1}){2}", baseName, counter, ext))
            If Not File.Exists(candidate) Then Return candidate
            counter += 1
        End While
        Return candidate
    End Function

    Public Function EnsureCategoryId(conn As OleDbConnection, categoryName As String) As Object
        If String.IsNullOrEmpty(categoryName) Then Return DBNull.Value
        Dim cleanCat As String = categoryName.Trim()
        If String.IsNullOrEmpty(cleanCat) Then Return DBNull.Value
        Try
            Using cmdFind As New OleDbCommand("SELECT CatID FROM BookCategories WHERE CategoryName = ?", conn)
                cmdFind.Parameters.AddWithValue("?", cleanCat)
                Dim res = cmdFind.ExecuteScalar()
                If res IsNot Nothing AndAlso res IsNot DBNull.Value Then
                    Return Convert.ToInt32(res)
                End If
            End Using
            Using cmdIns As New OleDbCommand("INSERT INTO BookCategories (CategoryName) VALUES (?)", conn)
                cmdIns.Parameters.AddWithValue("?", cleanCat)
                cmdIns.ExecuteNonQuery()
            End Using
            Using cmdFind2 As New OleDbCommand("SELECT CatID FROM BookCategories WHERE CategoryName = ?", conn)
                cmdFind2.Parameters.AddWithValue("?", cleanCat)
                Dim res2 = cmdFind2.ExecuteScalar()
                If res2 IsNot Nothing AndAlso res2 IsNot DBNull.Value Then
                    Return Convert.ToInt32(res2)
                End If
            End Using
        Catch
        End Try
        Return DBNull.Value
    End Function

    Public Sub SyncBookToSupabaseAsync(title As String, author As String, genre As String, isbn As String, libName As String, bookFormat As String, filePath As String, fileHash As String, fileSize As Long, linkStatus As String, externalUrl As String, coverUrl As String)
        Task.Run(Sub()
            Try
                Dim q As String = Chr(34)
                Dim Esc As Func(Of String, String) = Function(s As String) As String
                    If String.IsNullOrEmpty(s) Then Return ""
                    Return s.Replace("\", "\\").Replace(q, "\" & q).Replace(vbCr, " ").Replace(vbLf, " ").Trim()
                End Function

                Dim isEb As String = If(String.IsNullOrEmpty(bookFormat) OrElse bookFormat.Equals("Physical", StringComparison.OrdinalIgnoreCase), "false", "true")
                Dim readUrl As String = If(Not String.IsNullOrEmpty(externalUrl), externalUrl, filePath)

                Dim sb As New StringBuilder("{")
                sb.AppendFormat("{0}title{0}:{0}{1}{0},", q, Esc(title))
                sb.AppendFormat("{0}author{0}:{0}{1}{0},", q, Esc(If(String.IsNullOrEmpty(author), "Unknown Author", author)))
                sb.AppendFormat("{0}genre{0}:{0}{1}{0},", q, Esc(genre))
                sb.AppendFormat("{0}isbn{0}:{0}{1}{0},", q, Esc(isbn))
                sb.AppendFormat("{0}library_name{0}:{0}{1}{0},", q, Esc(libName))
                sb.AppendFormat("{0}is_ebook{0}:{1},", q, isEb)
                sb.AppendFormat("{0}ebook_format{0}:{0}{1}{0},", q, Esc(bookFormat))
                sb.AppendFormat("{0}book_format{0}:{0}{1}{0},", q, Esc(bookFormat))
                sb.AppendFormat("{0}file_path{0}:{0}{1}{0},", q, Esc(filePath))
                sb.AppendFormat("{0}file_hash{0}:{0}{1}{0},", q, Esc(fileHash))
                sb.AppendFormat("{0}file_size_bytes{0}:{1},", q, fileSize)
                sb.AppendFormat("{0}link_status{0}:{0}{1}{0},", q, Esc(linkStatus))
                sb.AppendFormat("{0}external_url{0}:{0}{1}{0},", q, Esc(externalUrl))
                sb.AppendFormat("{0}reading_url{0}:{0}{1}{0},", q, Esc(readUrl))
                sb.AppendFormat("{0}cover_path{0}:{0}{1}{0}", q, Esc(coverUrl))
                sb.Append("}")

                Dim req As HttpWebRequest = DirectCast(WebRequest.Create(SUPABASE_URL & "/rest/v1/books"), HttpWebRequest)
                req.Method = "POST"
                req.ContentType = "application/json"
                req.Headers.Add("apikey", SUPABASE_KEY)
                req.Headers.Add("Authorization", "Bearer " & SUPABASE_KEY)
                req.Headers.Add("Prefer", "return=minimal")
                req.Timeout = 8000

                Dim bodyBytes As Byte() = Encoding.UTF8.GetBytes(sb.ToString())
                req.ContentLength = bodyBytes.Length
                Using st = req.GetRequestStream()
                    st.Write(bodyBytes, 0, bodyBytes.Length)
                End Using
                Using resp = req.GetResponse()
                End Using
            Catch
            End Try
        End Sub)
    End Sub
    
    Public Sub LoadImageSafe(pic As PictureBox, imagePath As String)
        pic.Image = Nothing
        If String.IsNullOrEmpty(imagePath) Then Return
        Try
            If imagePath.StartsWith("http") Then
                Using client As New WebClient()
                    Dim bytes = client.DownloadData(imagePath)
                    Using ms As New MemoryStream(bytes)
                        pic.Image = Image.FromStream(ms)
                        pic.Image = CType(pic.Image.Clone(), Image)
                    End Using
                End Using
            Else
                Dim localPath = imagePath
                If Not Path.IsPathRooted(localPath) Then
                    localPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, localPath)
                End If
                If File.Exists(localPath) Then
                    Dim bytes = File.ReadAllBytes(localPath)
                    Using ms As New MemoryStream(bytes)
                        pic.Image = Image.FromStream(ms)
                        pic.Image = CType(pic.Image.Clone(), Image)
                    End Using
                End If
            End If
        Catch
            pic.Image = Nothing
        End Try
    End Sub

    Public Function EnsureLocalImage(id As Integer, url As String, suffix As String) As String
        If String.IsNullOrEmpty(url) OrElse Not url.StartsWith("http") Then Return url
        Try
            Dim dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "BookImages")
            If Not Directory.Exists(dir) Then Directory.CreateDirectory(dir)
            
            Dim ext = ".jpg"
            If url.ToLower().Contains(".png") Then ext = ".png"
            If url.ToLower().Contains(".gif") Then ext = ".gif"
            
            Dim localName = String.Format("book_{0}_{1}{2}", id, suffix, ext)
            Dim localPath = Path.Combine(dir, localName)
            
            Using client As New WebClient()
                client.DownloadFile(url, localPath)
            End Using
            
            Return "BookImages/" & localName
        Catch
            Return url
        End Try
    End Function

    Public Sub ExportBooksToCsv(libraryName As String)
        Using sfd As New SaveFileDialog()
            sfd.Filter = "CSV files (*.csv)|*.csv"
            sfd.FileName = "Library_Report_" & DateTime.Now.ToString("yyyyMMdd") & ".csv"
            If sfd.ShowDialog() = DialogResult.OK Then
                Try
                    Using conn As New OleDbConnection(connString)
                        conn.Open()
                        Dim cmd As New OleDbCommand("SELECT ID, Title, Author, ISBN, PubYear, Pages, Genre, BookFormat, FilePath, LinkStatus FROM Books WHERE LibraryName = ? ORDER BY ID DESC", conn)
                        cmd.Parameters.AddWithValue("?", libraryName)
                        Dim dt As New DataTable()
                        Using adapter As New OleDbDataAdapter(cmd)
                            adapter.Fill(dt)
                        End Using
                        
                        Using sw As New StreamWriter(sfd.FileName, False, Encoding.UTF8)
                            ' Write headers
                            Dim colNames As New List(Of String)()
                            For Each col As DataColumn In dt.Columns
                                colNames.Add(col.ColumnName)
                            Next
                            sw.WriteLine(String.Join(",", colNames.ToArray()))
                            
                            ' Write data
                            For Each row As DataRow In dt.Rows
                                Dim fields As New List(Of String)()
                                For Each col As DataColumn In dt.Columns
                                    Dim val = row(col).ToString()
                                    val = val.Replace("""", """""")
                                    If val.Contains(",") OrElse val.Contains("""") OrElse val.Contains(vbCrLf) Then
                                        val = """" & val & """"
                                    End If
                                    fields.Add(val)
                                Next
                                sw.WriteLine(String.Join(",", fields.ToArray()))
                            Next
                        End Using
                    End Using
                    MessageBox.Show("Library books exported successfully to CSV!", "Export Complete", MessageBoxButtons.OK, MessageBoxIcon.Information)
                Catch ex As Exception
                    MessageBox.Show("Export failed: " & ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error)
                End Try
            End If
        End Using
    End Sub

    Public Function JsonExtractValue(json As String, key As String) As String
        Try
            Dim pattern As String = """" & key & """\s*:\s*""([^""]*)"""
            Dim m = Regex.Match(json, pattern, RegexOptions.IgnoreCase)
            If m.Success Then
                Return m.Groups(1).Value.Replace(Chr(92) & Chr(34), Chr(34)).Replace(Chr(92) & "/", "/").Trim()
            End If
            Dim patternNum As String = """" & key & """\s*:\s*([0-9\.\+\-eE]+|true|false|null)"
            m = Regex.Match(json, patternNum, RegexOptions.IgnoreCase)
            If m.Success Then
                Dim val = m.Groups(1).Value.Trim()
                If val.ToLower() = "null" Then Return ""
                Return val
            End If
        Catch
        End Try
        Return ""
    End Function

    Public Function GeminiExtractField(json As String, key As String) As String
        Dim pattern As String = """" & key & """\s*:\s*""((?:[^""]|\\"")*)"""
        Dim m = Regex.Match(json, pattern, RegexOptions.IgnoreCase)
        If m.Success Then
            Return m.Groups(1).Value.Replace("\n", " ").Replace(Chr(92) & Chr(34), Chr(34)).Replace(Chr(92) & "/", "/").Trim()
        End If
        Dim patternNum As String = """" & key & """\s*:\s*([0-9]+)"
        m = Regex.Match(json, patternNum, RegexOptions.IgnoreCase)
        If m.Success Then
            Return m.Groups(1).Value.Trim()
        End If
        Return ""
    End Function

    ' --- Web Server Module ---
    Public Sub StartWebServer()
        Try
            If listener IsNot Nothing Then StopWebServer()
            listener = New HttpListener()
            listener.Prefixes.Add("http://localhost:8080/")
            listener.Start()
            While listener.IsListening
                Dim ctx = listener.GetContext()
                Task.Run(Sub() HandleWebRequest(ctx))
            End While
        Catch
        End Try
    End Sub

    Public Sub StopWebServer()
        Try
            If listener IsNot Nothing Then
                listener.Stop()
                listener.Close()
                listener = Nothing
            End If
        Catch
        End Try
    End Sub

    Private Sub HandleWebRequest(ctx As HttpListenerContext)
        Dim req = ctx.Request
        Dim resp = ctx.Response
        Dim rawPath = req.Url.AbsolutePath.ToLower()

        Try
            Dim webDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "web")
            Dim relPath = req.Url.AbsolutePath.TrimStart("/"c).Replace("/"c, Path.DirectorySeparatorChar)
            If String.IsNullOrEmpty(relPath) Then relPath = "index.html"
            Dim localFilePath = Path.Combine(webDir, relPath)

            If rawPath = "/api/open-local" Then
                Dim targetPath As String = req.QueryString("path")
                Dim mode As String = If(req.QueryString("mode"), "book")
                If Not String.IsNullOrEmpty(targetPath) AndAlso File.Exists(targetPath) Then
                    If mode = "folder" Then
                        Process.Start("explorer.exe", "/select,""" & targetPath & """")
                    Else
                        Process.Start(targetPath)
                    End If
                    Dim okBuf = Encoding.UTF8.GetBytes("{""ok"":true}")
                    resp.ContentType = "application/json"
                    resp.OutputStream.Write(okBuf, 0, okBuf.Length)
                Else
                    resp.StatusCode = 404
                    Dim errBuf = Encoding.UTF8.GetBytes("{""ok"":false,""error"":""File not found on local PC""}")
                    resp.ContentType = "application/json"
                    resp.OutputStream.Write(errBuf, 0, errBuf.Length)
                End If
            ElseIf File.Exists(localFilePath) Then
                Dim ext = Path.GetExtension(localFilePath).ToLower()
                Dim mime = "application/octet-stream"
                If ext = ".html" OrElse ext = ".htm" Then mime = "text/html; charset=UTF-8"
                If ext = ".css" Then mime = "text/css; charset=UTF-8"
                If ext = ".js" Then mime = "application/javascript; charset=UTF-8"
                If ext = ".json" Then mime = "application/json; charset=UTF-8"
                If ext = ".png" Then mime = "image/png"
                If ext = ".jpg" OrElse ext = ".jpeg" Then mime = "image/jpeg"
                If ext = ".svg" Then mime = "image/svg+xml"

                Dim bytes = File.ReadAllBytes(localFilePath)
                resp.ContentType = mime
                resp.ContentLength64 = bytes.Length
                resp.OutputStream.Write(bytes, 0, bytes.Length)
            ElseIf rawPath = "/" Or rawPath = "/index.html" Then
                Dim html = GetWebDashboardHtml()
                Dim buf = Encoding.UTF8.GetBytes(html)
                ctx.Response.ContentEncoding = Encoding.UTF8
                resp.ContentType = "text/html; charset=UTF-8"
                resp.ContentLength64 = buf.Length
                resp.OutputStream.Write(buf, 0, buf.Length)
            ElseIf rawPath = "/api/books" Then
                Dim json = GetBooksJson()
                Dim buf = Encoding.UTF8.GetBytes(json)
                ctx.Response.ContentEncoding = Encoding.UTF8
                resp.ContentType = "application/json; charset=UTF-8"
                resp.ContentLength64 = buf.Length
                resp.OutputStream.Write(buf, 0, buf.Length)
            ElseIf rawPath = "/api/stats" Then
                Dim libCount = 0
                Dim bookCount = 0
                Using conn As New OleDbConnection(connString)
                    conn.Open()
                    Dim cmdL As New OleDbCommand("SELECT COUNT(*) FROM Libraries", conn)
                    libCount = Convert.ToInt32(cmdL.ExecuteScalar())
                    Dim cmdB As New OleDbCommand("SELECT COUNT(*) FROM Books", conn)
                    bookCount = Convert.ToInt32(cmdB.ExecuteScalar())
                End Using
                Dim json = String.Format("{{""libraries"":""{0}"",""books"":""{1}""}}", libCount, bookCount)
                Dim buf = Encoding.UTF8.GetBytes(json)
                resp.ContentType = "application/json"
                resp.OutputStream.Write(buf, 0, buf.Length)
            Else
                resp.StatusCode = 404
            End If
        Catch
            resp.StatusCode = 500
        Finally
            resp.Close()
        End Try
    End Sub

    Private Function GetBooksJson() As String
        Try
            Using conn As New OleDbConnection(connString)
                conn.Open()
                Dim cmd As New OleDbCommand("SELECT TOP 100 Title, Author, ISBN, BookFormat, FilePath, LinkStatus, Genre FROM Books WHERE LibraryName = ? ORDER BY ID DESC", conn)
                cmd.Parameters.AddWithValue("?", currentLibrary)
                Dim reader = cmd.ExecuteReader()
                Dim sb As New StringBuilder("[")
                While reader.Read()
                    sb.AppendFormat("{{""title"":""{0}"",""author"":""{1}"",""isbn"":""{2}"",""format"":""{3}"",""path"":""{4}"",""status"":""{5}"",""genre"":""{6}""}},",
                                     reader("Title").ToString().Replace("""", "'"),
                                     reader("Author").ToString().Replace("""", "'"),
                                     reader("ISBN").ToString(),
                                     If(reader("BookFormat") Is DBNull.Value, "Physical", reader("BookFormat").ToString()),
                                     If(reader("FilePath") Is DBNull.Value, "", reader("FilePath").ToString().Replace("\", "\\").Replace("""", "'")),
                                     If(reader("LinkStatus") Is DBNull.Value, "Physical", reader("LinkStatus").ToString()),
                                     If(reader("Genre") Is DBNull.Value, "", reader("Genre").ToString().Replace("""", "'")))
                End While
                If sb.Length > 1 Then sb.Length -= 1
                sb.Append("]")
                Return sb.ToString()
            End Using
        Catch
            Return "[]"
        End Try
    End Function

    Private Function GetWebDashboardHtml() As String
        Return "<!DOCTYPE html><html><head><meta charset='UTF-8'><title>My K Library Dashboard</title>" & _
        "<style>" & _
        "body { font-family: 'Segoe UI', system-ui, -apple-system, sans-serif; background: #fafafa; margin: 0; padding: 24px; color: #333; }" & _
        ".container { max-width: 900px; margin: 0 auto; }" & _
        ".card { background: white; border-radius: 12px; padding: 24px; box-shadow: 0 4px 12px rgba(0,0,0,0.05); border: 1px solid #eaeaea; margin-bottom: 24px; }" & _
        "h1 { font-size: 2.2rem; margin: 0; color: #263238; font-weight: 700; }" & _
        ".subtitle { color: #78909c; margin: 6px 0 0 0; font-size: 0.95rem; }" & _
        ".search-bar { width: 100%; padding: 12px 16px; border-radius: 8px; border: 1px solid #cfd8dc; font-size: 1rem; margin: 16px 0; outline: none; transition: 0.2s; box-sizing: border-box; }" & _
        ".search-bar:focus { border-color: #2196f3; box-shadow: 0 0 0 3px rgba(33, 150, 243, 0.15); }" & _
        ".book-list { display: flex; flex-direction: column; gap: 12px; }" & _
        ".book-item { display: flex; align-items: center; padding: 16px; background: #fff; border: 1px solid #eceff1; border-radius: 8px; transition: transform 0.2s, box-shadow 0.2s; }" & _
        ".book-item:hover { transform: translateY(-2px); box-shadow: 0 4px 10px rgba(0,0,0,0.04); }" & _
        ".book-icon { font-size: 1.8rem; margin-right: 16px; }" & _
        ".book-info { flex: 1; }" & _
        ".book-title { font-weight: 600; color: #37474f; font-size: 1.1rem; margin-bottom: 4px; }" & _
        ".book-author { color: #78909c; font-size: 0.9rem; }" & _
        ".isbn-tag { font-size: 0.75rem; background: #eceff1; padding: 2px 6px; border-radius: 4px; color: #546e7a; margin-left: 8px; font-family: monospace; }" & _
        "</style></head><body>" & _
        "<div class='container'>" & _
        "  <div class='card'><h1>📂 My K Library</h1><p class='subtitle'>Minimalist Web Archive Dashboard (v2.2)</p></div>" & _
        "  <input type='text' id='search' class='search-bar' placeholder='Search by title, author, format or isbn...' onkeyup='filterBooks()'>" & _
        "  <div class='card'>" & _
        "    <h3 style='margin-top:0; color:#455a64;'>Books Collection</h3>" & _
        "    <div id='bookList' class='book-list'>Loading books...</div>" & _
        "  </div>" & _
        "</div>" & _
        "<script>" & _
        "let allBooks = [];" & _
        "async function load() {" & _
        "  try {" & _
        "    allBooks = await fetch('/api/books').then(r => r.json());" & _
        "    render(allBooks);" & _
        "  } catch(e) {" & _
        "    document.getElementById('bookList').innerHTML = '<span style=""color:red;"">Error loading collection.</span>';" & _
        "  }" & _
        "}" & _
        "function render(data) {" & _
        "  const list = document.getElementById('bookList');" & _
        "  if (data.length === 0) { list.innerHTML = '<i>No books in this library.</i>'; return; }" & _
        "  list.innerHTML = data.map(b => `" & _
        "    <div class='book-item'>" & _
        "      <div class='book-icon'>📕</div>" & _
        "      <div class='book-info'>" & _
        "        <div class='book-title'>${escapeHtml(b.title)} <span class='isbn-tag'>${escapeHtml(b.format || 'Physical')}</span> ${b.isbn ? `<span class='isbn-tag'>ISBN: ${escapeHtml(b.isbn)}</span>` : ''}</div>" & _
        "        <div class='book-author'>by ${escapeHtml(b.author || 'Unknown Author')} ${b.genre ? ' · ' + escapeHtml(b.genre) : ''}</div>" & _
        "      </div>" & _
        "    </div>`" & _
        "  ).join('');" & _
        "}" & _
        "function escapeHtml(str) {" & _
        "  if (!str) return '';" & _
        "  return str.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/\"\"/g, '&quot;');" & _
        "}" & _
        "function filterBooks() {" & _
        "  const q = document.getElementById('search').value.toLowerCase();" & _
        "  const filtered = allBooks.filter(b => " & _
        "    (b.title && b.title.toLowerCase().includes(q)) || " & _
        "    (b.author && b.author.toLowerCase().includes(q)) || " & _
        "    (b.format && b.format.toLowerCase().includes(q)) || " & _
        "    (b.isbn && b.isbn.toLowerCase().includes(q))" & _
        "  );" & _
        "  render(filtered);" & _
        "}" & _
        "load();" & _
        "</script></body></html>"
    End Function
End Module

' ======================================================================
Public Module ThemeManager
    Public CurrentTheme As String = "Light Ivory"
    
    Public BackgroundColor As Color = Color.FromArgb(250, 250, 250)
    Public TextColor As Color = Color.FromArgb(38, 50, 56)
    Public PanelColor As Color = Color.FromArgb(245, 245, 245)
    Public AccentColor As Color = Color.FromArgb(33, 150, 243)
    Public GridHeaderColor As Color = Color.FromArgb(45, 52, 71)
    
    Public Sub SetTheme(themeName As String)
        CurrentTheme = themeName
        If themeName = "Dark Slate" Then
            BackgroundColor = Color.FromArgb(33, 33, 33)
            TextColor = Color.FromArgb(245, 245, 245)
            PanelColor = Color.FromArgb(42, 42, 42)
            AccentColor = Color.FromArgb(144, 202, 249)
            GridHeaderColor = Color.FromArgb(21, 21, 21)
        Else
            BackgroundColor = Color.FromArgb(250, 250, 250)
            TextColor = Color.FromArgb(38, 50, 56)
            PanelColor = Color.FromArgb(245, 245, 245)
            AccentColor = Color.FromArgb(30, 136, 229)
            GridHeaderColor = Color.FromArgb(45, 52, 71)
        End If
    End Sub
    
    Public Sub ApplyTheme(f As Form)
        f.BackColor = BackgroundColor
        f.ForeColor = TextColor
        For Each ctrl As Control In f.Controls
            ApplyThemeToControl(ctrl)
        Next
    End Sub
    
    Private Sub ApplyThemeToControl(c As Control)
        ' Exclude controls in the sidebar or fixed dark header banners
        If c.Name = "pnlTopBanner" OrElse (c.Parent IsNot Nothing AndAlso (c.Parent.Name = "pnlTopBanner" OrElse (c.Parent.Parent IsNot Nothing AndAlso c.Parent.Parent.Name = "pnlTopBanner"))) Then
            Return
        End If
        If c.Parent IsNot Nothing AndAlso (c.Parent.Name = "pnlSidebar" OrElse (c.Parent.Parent IsNot Nothing AndAlso c.Parent.Parent.Name = "pnlSidebar")) Then
            If TypeOf c Is Label Then
                If c.Name = "lblBrand" Then
                    c.ForeColor = Color.White
                ElseIf c.Name = "lblRole" Then
                    c.ForeColor = Color.FromArgb(176, 190, 197)
                Else
                    c.ForeColor = Color.FromArgb(207, 216, 220)
                End If
            End If
            ' Skip altering colors for panels and buttons in sidebar
            For Each child As Control In c.Controls
                ApplyThemeToControl(child)
            Next
            Return
        End If

        If TypeOf c Is Panel Then
            If c.Name = "pnlSidebar" Then
                c.BackColor = Color.FromArgb(34, 42, 53)
                c.ForeColor = Color.White
            ElseIf c.Name.StartsWith("card") Then
                c.BackColor = If(CurrentTheme = "Dark Slate", PanelColor, Color.White)
                c.ForeColor = TextColor
            Else
                c.BackColor = BackgroundColor
                c.ForeColor = TextColor
            End If
        ElseIf TypeOf c Is GroupBox Then
            c.ForeColor = TextColor
        ElseIf TypeOf c Is TabPage Then
            c.BackColor = BackgroundColor
            c.ForeColor = TextColor
        ElseIf TypeOf c Is Label Then
            If c.Name.EndsWith("Title") AndAlso c.Parent IsNot Nothing AndAlso c.Parent.Name.StartsWith("card") Then
                c.ForeColor = Color.Gray
            ElseIf c.Name.EndsWith("Val") AndAlso c.Parent IsNot Nothing AndAlso c.Parent.Name.StartsWith("card") Then
                c.ForeColor = AccentColor
            Else
                c.ForeColor = TextColor
            End If
        ElseIf TypeOf c Is TextBox Then
            If DirectCast(c, TextBox).ReadOnly Then
                c.BackColor = If(CurrentTheme = "Dark Slate", Color.FromArgb(50, 50, 50), Color.FromArgb(230, 230, 230))
            Else
                c.BackColor = If(CurrentTheme = "Dark Slate", Color.FromArgb(66, 66, 66), Color.White)
            End If
            c.ForeColor = TextColor
        ElseIf TypeOf c Is ComboBox Then
            c.BackColor = If(CurrentTheme = "Dark Slate", Color.FromArgb(66, 66, 66), Color.White)
            c.ForeColor = TextColor
        ElseIf TypeOf c Is ListBox Then
            c.BackColor = If(CurrentTheme = "Dark Slate", Color.FromArgb(66, 66, 66), Color.White)
            c.ForeColor = TextColor
        ElseIf TypeOf c Is DataGridView Then
            Dim dgv = DirectCast(c, DataGridView)
            dgv.BackgroundColor = BackgroundColor
            dgv.DefaultCellStyle.BackColor = If(CurrentTheme = "Dark Slate", Color.FromArgb(50, 50, 50), Color.White)
            dgv.DefaultCellStyle.ForeColor = TextColor
            dgv.GridColor = If(CurrentTheme = "Dark Slate", Color.FromArgb(66, 66, 66), Color.FromArgb(224, 224, 224))
            dgv.ColumnHeadersDefaultCellStyle.BackColor = GridHeaderColor
            dgv.ColumnHeadersDefaultCellStyle.ForeColor = Color.White
            dgv.AlternatingRowsDefaultCellStyle.BackColor = If(CurrentTheme = "Dark Slate", Color.FromArgb(40, 40, 40), Color.FromArgb(248, 249, 250))
            dgv.SelectionMode = DataGridViewSelectionMode.FullRowSelect
            dgv.DefaultCellStyle.SelectionBackColor = AccentColor
            dgv.DefaultCellStyle.SelectionForeColor = Color.White
        End If
        
        For Each child As Control In c.Controls
            ApplyThemeToControl(child)
        Next
    End Sub
End Module
' ======================================================================
' CLASS: LoginForm
' Description: Secure entry authentication page.
' ======================================================================
Public Class LoginForm
    Inherits Form
    Public UserName As String = ""
    Public UserRole As String = ""
    Private txtUser As TextBox
    Private txtPass As TextBox
    Private btnLogin As Button
    Private lblDbStatus As Label
    Private lblServerStatus As Label
    
    Public Sub New()
        Me.Text = "My K Library - Sign In"
        Me.Size = New Size(420, 395)
        Me.StartPosition = FormStartPosition.CenterScreen
        Me.FormBorderStyle = FormBorderStyle.FixedDialog
        Me.MaximizeBox = False
        Me.MinimizeBox = False
        Me.BackColor = Color.White
        Me.Font = New Font("Segoe UI", 9.5F)
        
        Dim pnlTop As New Panel() With {
            .Name = "pnlTopBanner",
            .Dock = DockStyle.Top,
            .Height = 70,
            .BackColor = Color.FromArgb(34, 42, 53)
        }
        Me.Controls.Add(pnlTop)
        
        Dim lblTitle As New Label() With {
            .Text = "📚 My K Library",
            .ForeColor = Color.White,
            .Font = New Font("Segoe UI Semibold", 13.5F, FontStyle.Bold),
            .Location = New Point(18, 14),
            .AutoSize = True
        }
        pnlTop.Controls.Add(lblTitle)
        
        Dim lblSub As New Label() With {
            .Text = "Enterprise & Cloud Edition",
            .ForeColor = Color.FromArgb(176, 190, 197),
            .Font = New Font("Segoe UI", 8.5F),
            .Location = New Point(22, 40),
            .AutoSize = True
        }
        pnlTop.Controls.Add(lblSub)
        
        Dim lblUser As New Label() With {.Text = "Username", .Location = New Point(35, 84), .AutoSize = True, .ForeColor = Color.FromArgb(71, 85, 105), .Font = New Font("Segoe UI Semibold", 8.5F, FontStyle.Bold)}
        Me.Controls.Add(lblUser)
        
        txtUser = New TextBox() With {.Location = New Point(35, 106), .Width = 335, .BorderStyle = BorderStyle.FixedSingle, .Font = New Font("Segoe UI", 10.5F)}
        Me.Controls.Add(txtUser)
        
        Dim lblPass As New Label() With {.Text = "Password", .Location = New Point(35, 142), .AutoSize = True, .ForeColor = Color.FromArgb(71, 85, 105), .Font = New Font("Segoe UI Semibold", 8.5F, FontStyle.Bold)}
        Me.Controls.Add(lblPass)
        
        txtPass = New TextBox() With {.Location = New Point(35, 164), .Width = 335, .BorderStyle = BorderStyle.FixedSingle, .Font = New Font("Segoe UI", 10.5F), .UseSystemPasswordChar = True}
        Me.Controls.Add(txtPass)
        
        btnLogin = New Button() With {
            .Text = "Sign In to Library",
            .Location = New Point(35, 206),
            .Width = 335,
            .Height = 38,
            .BackColor = Color.FromArgb(37, 99, 235),
            .ForeColor = Color.White,
            .FlatStyle = FlatStyle.Flat,
            .Font = New Font("Segoe UI Semibold", 10.0F, FontStyle.Bold),
            .Cursor = Cursors.Hand
        }
        btnLogin.FlatAppearance.BorderSize = 0
        AddHandler btnLogin.Click, AddressOf btnLogin_Click
        Me.Controls.Add(btnLogin)
        
        ' --- Backend Server State Panel ---
        Dim pnlState As New Panel() With {
            .Location = New Point(35, 256),
            .Width = 335,
            .Height = 82,
            .BackColor = Color.FromArgb(248, 250, 252),
            .BorderStyle = BorderStyle.FixedSingle
        }
        Me.Controls.Add(pnlState)
        
        Dim lblStateHeader As New Label() With {
            .Text = "BACKEND SERVER STATE",
            .Font = New Font("Segoe UI", 7.0F, FontStyle.Bold),
            .ForeColor = Color.FromArgb(100, 116, 139),
            .Location = New Point(10, 6),
            .AutoSize = True
        }
        pnlState.Controls.Add(lblStateHeader)
        
        lblDbStatus = New Label() With {
            .Text = "Checking database connectivity...",
            .Font = New Font("Segoe UI", 8.0F),
            .ForeColor = Color.FromArgb(51, 65, 85),
            .Location = New Point(10, 26),
            .AutoSize = True
        }
        pnlState.Controls.Add(lblDbStatus)
        
        lblServerStatus = New Label() With {
            .Text = "Checking server status...",
            .Font = New Font("Segoe UI", 8.0F),
            .ForeColor = Color.FromArgb(51, 65, 85),
            .Location = New Point(10, 48),
            .AutoSize = True
        }
        pnlState.Controls.Add(lblServerStatus)
        
        Me.AcceptButton = btnLogin
        CheckBackendStatus()
        ThemeManager.ApplyTheme(Me)
    End Sub

    Private Sub CheckBackendStatus()
        ' 1. Check Database
        Try
            Using conn As New OleDbConnection(Program.connString)
                conn.Open()
                Dim cmd As New OleDbCommand("SELECT COUNT(*) FROM Books", conn)
                Dim bCount = Convert.ToInt32(cmd.ExecuteScalar())
                lblDbStatus.Text = "🟢 Database: Connected (" & bCount & " books cataloged)"
                lblDbStatus.ForeColor = Color.FromArgb(22, 101, 52)
            End Using
        Catch ex As Exception
            lblDbStatus.Text = "🔴 Database: Connection Error (" & ex.Message & ")"
            lblDbStatus.ForeColor = Color.FromArgb(185, 28, 28)
        End Try
        
        ' 2. Live Check Supabase Cloud backend
        lblServerStatus.Text = "⏳ Cloud Backend: Checking Supabase..."
        lblServerStatus.ForeColor = Color.Gray
        Task.Run(Sub()
            Try
                Dim req = Net.WebRequest.Create(Program.SUPABASE_URL & "/rest/v1/books?select=id&limit=1")
                req.Headers.Add("apikey", Program.SUPABASE_KEY)
                req.Timeout = 4000
                Dim sw = Stopwatch.StartNew()
                Using resp = req.GetResponse()
                    sw.Stop()
                    If Me.IsHandleCreated AndAlso Not Me.IsDisposed Then
                        Me.BeginInvoke(Sub()
                            lblServerStatus.Text = "🟢 Supabase Cloud: Online (" & sw.ElapsedMilliseconds & " ms)"
                            lblServerStatus.ForeColor = Color.FromArgb(22, 101, 52)
                        End Sub)
                    End If
                End Using
            Catch ex As Exception
                If Me.IsHandleCreated AndAlso Not Me.IsDisposed Then
                    Me.BeginInvoke(Sub()
                        lblServerStatus.Text = "🔴 Cloud Backend: Offline (" & ex.Message & ")"
                        lblServerStatus.ForeColor = Color.FromArgb(185, 28, 28)
                    End Sub)
                End If
            End Try
        End Sub)
    End Sub
    
    Private Sub btnLogin_Click(sender As Object, e As EventArgs)
        Dim u = txtUser.Text.Trim()
        Dim p = txtPass.Text.Trim()
        
        If String.IsNullOrEmpty(u) Then Return
        
        Try
            Using conn As New OleDbConnection(Program.connString)
                conn.Open()
                Dim cmd As New OleDbCommand("SELECT [Role] FROM [Users] WHERE [Username] = ? AND [Password] = ?", conn)
                cmd.Parameters.AddWithValue("?", u)
                cmd.Parameters.AddWithValue("?", p)
                Dim res = cmd.ExecuteScalar()
                If res IsNot Nothing Then
                    UserName = u
                    UserRole = res.ToString()
                    Me.DialogResult = DialogResult.OK
                    Me.Close()
                Else
                    MessageBox.Show("Invalid credentials. Hint: admin / 2026", "Access Denied", MessageBoxButtons.OK, MessageBoxIcon.Error)
                End If
            End Using
        Catch ex As Exception
            MessageBox.Show("Login database check failed: " & ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub
End Class

' ======================================================================
' CLASS: ProgressForm
' Description: Simple helper dialog to track progress visually.
' ======================================================================
Public Class ProgressForm
    Inherits Form
    Public lblStatus As Label
    Public pb As ProgressBar
    
    Public Sub New(title As String)
        Me.Text = title
        Me.Size = New Size(400, 130)
        Me.StartPosition = FormStartPosition.CenterParent
        Me.FormBorderStyle = FormBorderStyle.FixedDialog
        Me.ControlBox = False
        Me.BackColor = Color.White
        
        lblStatus = New Label() With {.Text = "Starting...", .Location = New Point(20, 20), .Size = New Size(360, 25)}
        pb = New ProgressBar() With {.Location = New Point(20, 50), .Size = New Size(340, 20), .Style = ProgressBarStyle.Blocks}
        
        Me.Controls.Add(lblStatus)
        Me.Controls.Add(pb)
    End Sub
End Class

' ======================================================================
' CLASS: MainForm
' Description: Main window with library selector, toolbar, search, format filters, and books grid.
' ======================================================================
Public Class MainForm
    Inherits Form
    
    ' Layout containers
    Private pnlSidebar As Panel
    Private pnlContent As Panel
    Private pnlHeader As Panel
    Private pnlStats As Panel
    Private pnlGridActions As Panel
    Private pnlGrid As Panel
    
    ' Sidebar controls
    Private btnSidebarLibraries As Button
    Private btnSidebarScanner As Button
    Private btnSidebarSettings As Button
    Private btnSidebarLock As Button
    Private btnSidebarTouch As Button
    Private btnSidebarLogout As Button
    
    ' Toolbar / search controls
    Private cmbLibraries As ComboBox
    Private cmbFormatFilter As ComboBox
    Private txtSearch As TextBox
    
    ' Stats card values
    Private lblCardBooksVal As Label
    Private lblCardEbooksVal As Label
    Private lblCardCatVal As Label
    Private lblCardServVal As Label
    
    ' Header labels
    Private lblLibraryTitle As Label
    Private lblSubTitle As Label
    
    ' Grid controls
    Private dgvBooks As DataGridView
    Private bsBooks As BindingSource
    
    ' Grid actions
    Private btnAdd As Button
    Private btnEdit As Button
    Private btnDelete As Button
    Private btnOpenBook As Button
    Private btnOpenFolder As Button
    Private btnScanPcEbooks As Button
    Private btnReadOnline As Button
    
    Public Sub New()
        InitializeComponent()
        LoadWindowSize()
        LoadLibraries()
        UpdateLockStatus()
        ApplyTouchMode()
        ThemeManager.ApplyTheme(Me)
    End Sub
    
    Private Sub InitializeComponent()
        Me.Text = "My K Library - 2.2.0 (PC eBook Scanner & Cloud Edition)"
        Me.Size = New Size(1180, 700)
        Me.MinimumSize = New Size(920, 580)
        Me.StartPosition = FormStartPosition.CenterScreen
        Me.Font = New Font("Segoe UI", Program.BaseFontSize)
        Me.DoubleBuffered = True
        
        bsBooks = New BindingSource()
        
        ' 1. Sidebar Panel (docked Left)
        pnlSidebar = New Panel() With {
            .Name = "pnlSidebar",
            .Dock = DockStyle.Left,
            .Width = 240,
            .BackColor = Color.FromArgb(34, 42, 53)
        }
        Me.Controls.Add(pnlSidebar)
        
        ' Brand / logo
        Dim lblBrand As New Label() With {
            .Name = "lblBrand",
            .Text = "📚 K-LIBRARY v2.2",
            .Font = New Font("Segoe UI Semibold", 13.5F, FontStyle.Bold),
            .ForeColor = Color.White,
            .Location = New Point(18, 25),
            .AutoSize = True
        }
        pnlSidebar.Controls.Add(lblBrand)
        
        Dim lblRole As New Label() With {
            .Name = "lblRole",
            .Text = "Role: " & Program.SessionRole,
            .Font = New Font("Segoe UI", 8.5F, FontStyle.Italic),
            .ForeColor = Color.FromArgb(176, 190, 197),
            .Location = New Point(18, 52),
            .AutoSize = True
        }
        pnlSidebar.Controls.Add(lblRole)
        
        Dim pnlSep As New Panel() With {
            .Size = New Size(204, 1),
            .Location = New Point(18, 75),
            .BackColor = Color.FromArgb(55, 71, 79)
        }
        pnlSidebar.Controls.Add(pnlSep)
        
        ' Navigation buttons in sidebar
        btnSidebarLibraries = New Button() With {
            .Text = "   📂 Library Manager",
            .Location = New Point(10, 95),
            .Width = 220,
            .Height = 40,
            .FlatStyle = FlatStyle.Flat,
            .ForeColor = Color.White,
            .Font = New Font("Segoe UI", 9.5F),
            .TextAlign = ContentAlignment.MiddleLeft,
            .Cursor = Cursors.Hand
        }
        btnSidebarLibraries.FlatAppearance.BorderSize = 0
        btnSidebarLibraries.FlatAppearance.MouseOverBackColor = Color.FromArgb(48, 58, 73)
        AddHandler btnSidebarLibraries.Click, AddressOf btnSidebarLibraries_Click
        pnlSidebar.Controls.Add(btnSidebarLibraries)

        btnSidebarScanner = New Button() With {
            .Text = "   🔍 Scan PC eBooks",
            .Location = New Point(10, 140),
            .Width = 220,
            .Height = 40,
            .FlatStyle = FlatStyle.Flat,
            .ForeColor = Color.FromArgb(129, 230, 217),
            .Font = New Font("Segoe UI Semibold", 9.5F, FontStyle.Bold),
            .TextAlign = ContentAlignment.MiddleLeft,
            .Cursor = Cursors.Hand
        }
        btnSidebarScanner.FlatAppearance.BorderSize = 0
        btnSidebarScanner.FlatAppearance.MouseOverBackColor = Color.FromArgb(48, 58, 73)
        AddHandler btnSidebarScanner.Click, AddressOf btnScanPcEbooks_Click
        pnlSidebar.Controls.Add(btnSidebarScanner)
        
        btnSidebarSettings = New Button() With {
            .Text = "   ⚙ Settings",
            .Location = New Point(10, 185),
            .Width = 220,
            .Height = 40,
            .FlatStyle = FlatStyle.Flat,
            .ForeColor = Color.White,
            .Font = New Font("Segoe UI", 9.5F),
            .TextAlign = ContentAlignment.MiddleLeft,
            .Cursor = Cursors.Hand
        }
        btnSidebarSettings.FlatAppearance.BorderSize = 0
        btnSidebarSettings.FlatAppearance.MouseOverBackColor = Color.FromArgb(48, 58, 73)
        AddHandler btnSidebarSettings.Click, AddressOf btnSidebarSettings_Click
        pnlSidebar.Controls.Add(btnSidebarSettings)
        
        btnSidebarLock = New Button() With {
            .Location = New Point(10, 230),
            .Width = 220,
            .Height = 40,
            .FlatStyle = FlatStyle.Flat,
            .Font = New Font("Segoe UI", 9.5F, FontStyle.Bold),
            .TextAlign = ContentAlignment.MiddleLeft,
            .Cursor = Cursors.Hand
        }
        btnSidebarLock.FlatAppearance.BorderSize = 0
        btnSidebarLock.FlatAppearance.MouseOverBackColor = Color.FromArgb(48, 58, 73)
        AddHandler btnSidebarLock.Click, AddressOf btnSidebarLock_Click
        pnlSidebar.Controls.Add(btnSidebarLock)
        
        btnSidebarTouch = New Button() With {
            .Text = "   🖐️ Touch Mode",
            .Location = New Point(10, 275),
            .Width = 220,
            .Height = 40,
            .FlatStyle = FlatStyle.Flat,
            .ForeColor = Color.White,
            .Font = New Font("Segoe UI", 9.5F),
            .TextAlign = ContentAlignment.MiddleLeft,
            .Cursor = Cursors.Hand
        }
        btnSidebarTouch.FlatAppearance.BorderSize = 0
        btnSidebarTouch.FlatAppearance.MouseOverBackColor = Color.FromArgb(48, 58, 73)
        AddHandler btnSidebarTouch.Click, AddressOf btnSidebarTouch_Click
        pnlSidebar.Controls.Add(btnSidebarTouch)
        
        btnSidebarLogout = New Button() With {
            .Text = "   🚪 Sign Out",
            .Location = New Point(10, 320),
            .Width = 220,
            .Height = 40,
            .FlatStyle = FlatStyle.Flat,
            .ForeColor = Color.White,
            .Font = New Font("Segoe UI", 9.5F),
            .TextAlign = ContentAlignment.MiddleLeft,
            .Cursor = Cursors.Hand
        }
        btnSidebarLogout.FlatAppearance.BorderSize = 0
        btnSidebarLogout.FlatAppearance.MouseOverBackColor = Color.FromArgb(48, 58, 73)
        AddHandler btnSidebarLogout.Click, AddressOf btnSidebarLogout_Click
        pnlSidebar.Controls.Add(btnSidebarLogout)
        
        ' User status at bottom of sidebar
        Dim pnlSidebarStatus As New Panel() With {
            .Dock = DockStyle.Bottom,
            .Height = 60,
            .BackColor = Color.Transparent
        }
        pnlSidebar.Controls.Add(pnlSidebarStatus)
        
        Dim lblStatusUser As New Label() With {
            .Text = "User: " & Program.SessionUser,
            .Font = New Font("Segoe UI", 8.0F),
            .ForeColor = Color.FromArgb(144, 164, 174),
            .Location = New Point(18, 12),
            .AutoSize = True
        }
        pnlSidebarStatus.Controls.Add(lblStatusUser)
        
        Dim lblStatusRole As New Label() With {
            .Text = "Status: Online",
            .Font = New Font("Segoe UI", 8.0F),
            .ForeColor = Color.FromArgb(76, 175, 80),
            .Location = New Point(18, 30),
            .AutoSize = True
        }
        pnlSidebarStatus.Controls.Add(lblStatusRole)
        
        ' 2. Main Content Panel (docked Fill)
        pnlContent = New Panel() With {
            .Name = "pnlContent",
            .Dock = DockStyle.Fill
        }
        Me.Controls.Add(pnlContent)
        
        pnlSidebar.SendToBack()
        pnlContent.BringToFront()
        
        ' 3. Header Panel (docked Top inside Content)
        pnlHeader = New Panel() With {
            .Name = "pnlHeader",
            .Dock = DockStyle.Top,
            .Height = 85
        }
        pnlContent.Controls.Add(pnlHeader)
        
        lblLibraryTitle = New Label() With {
            .Name = "lblLibraryTitle",
            .Text = Program.currentLibrary,
            .Font = New Font("Segoe UI Semibold", 15.0F, FontStyle.Bold),
            .Location = New Point(25, 20),
            .AutoSize = True
        }
        pnlHeader.Controls.Add(lblLibraryTitle)
        
        lblSubTitle = New Label() With {
            .Name = "lblSubTitle",
            .Text = "Manage physical & digital eBooks (.pdf, .epub, .mobi, .azw3, .djvu), categorize & verify links",
            .Font = New Font("Segoe UI", 8.5F),
            .ForeColor = Color.Gray,
            .Location = New Point(25, 48),
            .AutoSize = True
        }
        pnlHeader.Controls.Add(lblSubTitle)
        
        ' Search, Format Filter, and Library Selector controls arranged on the right of header
        Dim pnlHeaderRight As New Panel() With {
            .Name = "pnlHeaderRight",
            .Dock = DockStyle.Right,
            .Width = 540,
            .BackColor = Color.Transparent
        }
        pnlHeader.Controls.Add(pnlHeaderRight)
        
        Dim lblSelectLib As New Label() With {
            .Text = "Library:",
            .Font = New Font("Segoe UI Semibold", 9.0F, FontStyle.Bold),
            .Location = New Point(5, 32),
            .AutoSize = True
        }
        pnlHeaderRight.Controls.Add(lblSelectLib)
        
        cmbLibraries = New ComboBox() With {
            .Location = New Point(58, 28),
            .Width = 125,
            .DropDownStyle = ComboBoxStyle.DropDownList
        }
        AddHandler cmbLibraries.SelectedIndexChanged, AddressOf cmbLibraries_SelectedIndexChanged
        pnlHeaderRight.Controls.Add(cmbLibraries)

        Dim lblFormat As New Label() With {
            .Text = "Format:",
            .Font = New Font("Segoe UI Semibold", 9.0F, FontStyle.Bold),
            .Location = New Point(192, 32),
            .AutoSize = True
        }
        pnlHeaderRight.Controls.Add(lblFormat)

        cmbFormatFilter = New ComboBox() With {
            .Location = New Point(246, 28),
            .Width = 100,
            .DropDownStyle = ComboBoxStyle.DropDownList
        }
        cmbFormatFilter.Items.AddRange(New String() {"All Formats", "All eBooks", "PDF", "EPUB", "MOBI", "AZW3", "DJVU", "Physical", "Broken Links"})
        cmbFormatFilter.SelectedIndex = 0
        AddHandler cmbFormatFilter.SelectedIndexChanged, AddressOf ApplyCatalogFilters
        pnlHeaderRight.Controls.Add(cmbFormatFilter)
        
        Dim lblSearch As New Label() With {
            .Text = "Search:",
            .Font = New Font("Segoe UI Semibold", 9.0F, FontStyle.Bold),
            .Location = New Point(355, 32),
            .AutoSize = True
        }
        pnlHeaderRight.Controls.Add(lblSearch)
        
        txtSearch = New TextBox() With {
            .Location = New Point(406, 28),
            .Width = 120,
            .BorderStyle = BorderStyle.FixedSingle,
            .Font = New Font("Segoe UI", 9.5F)
        }
        AddHandler txtSearch.TextChanged, AddressOf ApplyCatalogFilters
        pnlHeaderRight.Controls.Add(txtSearch)
        
        ' 4. Stats Panel (docked Top)
        pnlStats = New Panel() With {
            .Name = "pnlStats",
            .Dock = DockStyle.Top,
            .Height = 75
        }
        pnlContent.Controls.Add(pnlStats)
        
        ' Card 1: Total Books
        Dim cardBooks As New Panel() With {
            .Name = "cardBooks",
            .Size = New Size(155, 58),
            .Location = New Point(25, 8),
            .BorderStyle = BorderStyle.None
        }
        pnlStats.Controls.Add(cardBooks)
        Dim lblCardBooksTitle As New Label() With {
            .Name = "lblCardBooksTitle",
            .Text = "TOTAL BOOKS",
            .Font = New Font("Segoe UI", 7.5F, FontStyle.Bold),
            .Location = New Point(12, 10),
            .AutoSize = True
        }
        cardBooks.Controls.Add(lblCardBooksTitle)
        lblCardBooksVal = New Label() With {
            .Name = "lblCardBooksVal",
            .Text = "0",
            .Font = New Font("Segoe UI Semibold", 13.0F, FontStyle.Bold),
            .Location = New Point(12, 26),
            .AutoSize = True
        }
        cardBooks.Controls.Add(lblCardBooksVal)

        ' Card 2: Digital eBooks
        Dim cardEbooks As New Panel() With {
            .Name = "cardEbooks",
            .Size = New Size(165, 58),
            .Location = New Point(195, 8),
            .BorderStyle = BorderStyle.None
        }
        pnlStats.Controls.Add(cardEbooks)
        Dim lblCardEbooksTitle As New Label() With {
            .Name = "lblCardEbooksTitle",
            .Text = "LOCAL PC E-BOOKS",
            .Font = New Font("Segoe UI", 7.5F, FontStyle.Bold),
            .Location = New Point(12, 10),
            .AutoSize = True
        }
        cardEbooks.Controls.Add(lblCardEbooksTitle)
        lblCardEbooksVal = New Label() With {
            .Name = "lblCardEbooksVal",
            .Text = "0",
            .Font = New Font("Segoe UI Semibold", 13.0F, FontStyle.Bold),
            .Location = New Point(12, 26),
            .AutoSize = True
        }
        cardEbooks.Controls.Add(lblCardEbooksVal)
        
        ' Card 3: Categories
        Dim cardCategories As New Panel() With {
            .Name = "cardCategories",
            .Size = New Size(155, 58),
            .Location = New Point(375, 8),
            .BorderStyle = BorderStyle.None
        }
        pnlStats.Controls.Add(cardCategories)
        Dim lblCardCatTitle As New Label() With {
            .Name = "lblCardCatTitle",
            .Text = "CATEGORIES",
            .Font = New Font("Segoe UI", 7.5F, FontStyle.Bold),
            .Location = New Point(12, 10),
            .AutoSize = True
        }
        cardCategories.Controls.Add(lblCardCatTitle)
        lblCardCatVal = New Label() With {
            .Name = "lblCardCatVal",
            .Text = "0",
            .Font = New Font("Segoe UI Semibold", 13.0F, FontStyle.Bold),
            .Location = New Point(12, 26),
            .AutoSize = True
        }
        cardCategories.Controls.Add(lblCardCatVal)
        
        ' Card 4: Dashboard Server
        Dim cardServer As New Panel() With {
            .Name = "cardServer",
            .Size = New Size(200, 58),
            .Location = New Point(545, 8),
            .BorderStyle = BorderStyle.None
        }
        pnlStats.Controls.Add(cardServer)
        Dim lblCardServTitle As New Label() With {
            .Name = "lblCardServTitle",
            .Text = "CLOUD BACKEND",
            .Font = New Font("Segoe UI", 7.5F, FontStyle.Bold),
            .Location = New Point(12, 10),
            .AutoSize = True
        }
        cardServer.Controls.Add(lblCardServTitle)
        lblCardServVal = New Label() With {
            .Name = "lblCardServVal",
            .Text = "Checking...",
            .Font = New Font("Segoe UI Semibold", 10.0F, FontStyle.Bold),
            .Location = New Point(12, 26),
            .AutoSize = True
        }
        cardServer.Controls.Add(lblCardServVal)
        
        ' 5. Grid Actions Toolbar (docked Top)
        pnlGridActions = New Panel() With {
            .Name = "pnlGridActions",
            .Dock = DockStyle.Top,
            .Height = 45
        }
        pnlContent.Controls.Add(pnlGridActions)
        
        btnAdd = New Button() With {
            .Text = "+ Add Book",
            .Location = New Point(25, 8),
            .Width = 105,
            .Height = 30,
            .BackColor = Color.FromArgb(46, 125, 50),
            .ForeColor = Color.White,
            .FlatStyle = FlatStyle.Flat,
            .Font = New Font("Segoe UI Semibold", 9.0F, FontStyle.Bold),
            .Cursor = Cursors.Hand
        }
        btnAdd.FlatAppearance.BorderSize = 0
        AddHandler btnAdd.Click, AddressOf btnAdd_Click
        pnlGridActions.Controls.Add(btnAdd)
        
        btnEdit = New Button() With {
            .Text = "✎ Edit",
            .Location = New Point(136, 8),
            .Width = 85,
            .Height = 30,
            .BackColor = Color.FromArgb(30, 136, 229),
            .ForeColor = Color.White,
            .FlatStyle = FlatStyle.Flat,
            .Font = New Font("Segoe UI Semibold", 9.0F, FontStyle.Bold),
            .Cursor = Cursors.Hand
        }
        btnEdit.FlatAppearance.BorderSize = 0
        AddHandler btnEdit.Click, AddressOf btnEdit_Click
        pnlGridActions.Controls.Add(btnEdit)
        
        btnDelete = New Button() With {
            .Text = "✖ Delete",
            .Location = New Point(227, 8),
            .Width = 85,
            .Height = 30,
            .BackColor = Color.FromArgb(211, 47, 47),
            .ForeColor = Color.White,
            .FlatStyle = FlatStyle.Flat,
            .Font = New Font("Segoe UI Semibold", 9.0F, FontStyle.Bold),
            .Cursor = Cursors.Hand
        }
        btnDelete.FlatAppearance.BorderSize = 0
        AddHandler btnDelete.Click, AddressOf btnDelete_Click
        pnlGridActions.Controls.Add(btnDelete)

        btnOpenBook = New Button() With {
            .Text = "📖 Open Book",
            .Location = New Point(320, 8),
            .Width = 120,
            .Height = 30,
            .BackColor = Color.FromArgb(13, 148, 136),
            .ForeColor = Color.White,
            .FlatStyle = FlatStyle.Flat,
            .Font = New Font("Segoe UI Semibold", 9.0F, FontStyle.Bold),
            .Cursor = Cursors.Hand
        }
        btnOpenBook.FlatAppearance.BorderSize = 0
        AddHandler btnOpenBook.Click, AddressOf btnOpenBook_Click
        pnlGridActions.Controls.Add(btnOpenBook)

        btnOpenFolder = New Button() With {
            .Text = "📂 Open Folder",
            .Location = New Point(446, 8),
            .Width = 122,
            .Height = 30,
            .BackColor = Color.FromArgb(71, 85, 105),
            .ForeColor = Color.White,
            .FlatStyle = FlatStyle.Flat,
            .Font = New Font("Segoe UI Semibold", 9.0F, FontStyle.Bold),
            .Cursor = Cursors.Hand
        }
        btnOpenFolder.FlatAppearance.BorderSize = 0
        AddHandler btnOpenFolder.Click, AddressOf btnOpenFolder_Click
        pnlGridActions.Controls.Add(btnOpenFolder)

        btnScanPcEbooks = New Button() With {
            .Text = "🔍 Scan PC eBooks & Update Links",
            .Location = New Point(576, 8),
            .Width = 225,
            .Height = 30,
            .BackColor = Color.FromArgb(124, 58, 237),
            .ForeColor = Color.White,
            .FlatStyle = FlatStyle.Flat,
            .Font = New Font("Segoe UI Semibold", 9.0F, FontStyle.Bold),
            .Cursor = Cursors.Hand
        }
        btnScanPcEbooks.FlatAppearance.BorderSize = 0
        AddHandler btnScanPcEbooks.Click, AddressOf btnScanPcEbooks_Click
        pnlGridActions.Controls.Add(btnScanPcEbooks)

        btnReadOnline = New Button() With {
            .Text = "🌐 Web Link",
            .Location = New Point(807, 8),
            .Width = 105,
            .Height = 30,
            .BackColor = Color.FromArgb(16, 185, 129),
            .ForeColor = Color.White,
            .FlatStyle = FlatStyle.Flat,
            .Font = New Font("Segoe UI Semibold", 9.0F, FontStyle.Bold),
            .Cursor = Cursors.Hand
        }
        btnReadOnline.FlatAppearance.BorderSize = 0
        AddHandler btnReadOnline.Click, AddressOf btnReadOnline_Click
        pnlGridActions.Controls.Add(btnReadOnline)
        
        ' 6. Grid Container Panel (docked Fill)
        pnlGrid = New Panel() With {
            .Name = "pnlGrid",
            .Dock = DockStyle.Fill,
            .Padding = New Padding(25, 5, 25, 25)
        }
        pnlContent.Controls.Add(pnlGrid)
        
        pnlHeader.BringToFront()
        pnlStats.BringToFront()
        pnlGridActions.BringToFront()
        pnlGrid.BringToFront()
        
        ' DataGridView
        dgvBooks = New DataGridView() With {
            .Dock = DockStyle.Fill,
            .AllowUserToAddRows = False,
            .AllowUserToDeleteRows = False,
            .ReadOnly = True,
            .SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            .MultiSelect = False,
            .BackgroundColor = Color.White,
            .BorderStyle = BorderStyle.None,
            .CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            .RowHeadersVisible = False,
            .EnableHeadersVisualStyles = False,
            .AllowUserToResizeRows = False
        }
        dgvBooks.RowTemplate.Height = 30
        dgvBooks.ColumnHeadersHeight = 32
        
        Try
            Dim dgvType = dgvBooks.GetType()
            Dim pi = dgvType.GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance Or System.Reflection.BindingFlags.NonPublic)
            If pi IsNot Nothing Then
                pi.SetValue(dgvBooks, True, Nothing)
            End If
        Catch
        End Try
        
        AddHandler dgvBooks.CellDoubleClick, AddressOf dgvBooks_CellDoubleClick
        AddHandler dgvBooks.CellFormatting, AddressOf dgvBooks_CellFormatting
        pnlGrid.Controls.Add(dgvBooks)
        
        AddHandler Me.FormClosing, AddressOf MainForm_FormClosing
    End Sub
    
    Public Sub LoadLibraries()
        cmbLibraries.Items.Clear()
        Try
            Using conn As New OleDbConnection(Program.connString)
                conn.Open()
                Dim cmd As New OleDbCommand("SELECT LibName FROM Libraries ORDER BY LibName", conn)
                Using reader = cmd.ExecuteReader()
                    While reader.Read()
                        cmbLibraries.Items.Add(reader("LibName").ToString())
                    End While
                End Using
            End Using
            If cmbLibraries.Items.Count > 0 Then
                cmbLibraries.SelectedItem = Program.currentLibrary
                If cmbLibraries.SelectedIndex = -1 Then cmbLibraries.SelectedIndex = 0
            End If
        Catch ex As Exception
            MessageBox.Show("Error loading libraries: " & ex.Message)
        End Try
    End Sub
    
    Private Sub cmbLibraries_SelectedIndexChanged(sender As Object, e As EventArgs)
        If cmbLibraries.SelectedItem IsNot Nothing Then
            Program.currentLibrary = cmbLibraries.SelectedItem.ToString()
            lblLibraryTitle.Text = Program.currentLibrary
            LoadBooks()
        End If
    End Sub
    
    Public Sub LoadBooks()
        Try
            Using conn As New OleDbConnection(Program.connString)
                conn.Open()
                Dim cmd As New OleDbCommand(
                    "SELECT B.[ID], B.[Title], B.[Author], B.[BookFormat] AS [Format], C.CategoryName AS [Book Category], B.[Genre], B.[LinkStatus] AS [Link Status], B.[FilePath], B.[FileHash], B.[FileSizeBytes], B.[ExternalUrl], B.[ReadingUrl], B.[IsEBook], B.[PubYear], B.[Pages], B.[ISBN], B.[Publisher], B.[Series], B.[CopyNum], B.[CoverPath], B.[BackPath], B.[Description], B.[Language], B.[Weight], B.[Dimensions], B.[LCCN], B.[OCLC], B.[Subjects], B.[AddedBy], B.[EditedBy], B.[Author2], B.[Author3], B.[Author4], B.[Author5], B.[Author6], B.[Author7], B.[Author8], B.[Author9], B.[Author10], B.[CoAuthors], B.CategoryID " &
                    "FROM Books AS B LEFT JOIN BookCategories AS C ON B.CategoryID = C.CatID " &
                    "WHERE B.LibraryName = ? ORDER BY B.ID DESC", conn)
                cmd.Parameters.AddWithValue("?", Program.currentLibrary)
                
                Dim adapter As New OleDbDataAdapter(cmd)
                Dim dt As New DataTable()
                adapter.Fill(dt)

                ' Ensure Format and Category fallback from Genre if CategoryID was not joined
                For Each r As DataRow In dt.Rows
                    If r.IsNull("Format") OrElse String.IsNullOrEmpty(r("Format").ToString()) Then
                        r("Format") = "Physical"
                    End If
                    If (r.IsNull("Book Category") OrElse String.IsNullOrEmpty(r("Book Category").ToString())) AndAlso Not r.IsNull("Genre") Then
                        r("Book Category") = r("Genre").ToString()
                    End If
                    If Not r.IsNull("FilePath") AndAlso Not String.IsNullOrEmpty(r("FilePath").ToString()) Then
                        Dim fp As String = r("FilePath").ToString()
                        If File.Exists(fp) Then
                            r("Link Status") = "Linked"
                        Else
                            r("Link Status") = "Broken Link"
                        End If
                    ElseIf r("Format").ToString().Equals("Physical", StringComparison.OrdinalIgnoreCase) Then
                        r("Link Status") = "Physical"
                    End If
                Next

                bsBooks.DataSource = dt
                dgvBooks.DataSource = bsBooks
            End Using
            
            ' Hide internal columns
            Dim hiddenCols As String() = {
                "CategoryID", "Genre", "CoverPath", "BackPath", "Description", "AddedBy", "EditedBy",
                "Subjects", "LCCN", "OCLC", "Weight", "Dimensions", "Language", "ReadingUrl", "IsEBook",
                "FileHash", "FileSizeBytes", "ExternalUrl", "CoAuthors", "CopyNum", "Series", "Publisher",
                "Author2", "Author3", "Author4", "Author5", "Author6", "Author7", "Author8", "Author9", "Author10"
            }
            For Each hc In hiddenCols
                If dgvBooks.Columns.Contains(hc) Then dgvBooks.Columns(hc).Visible = False
            Next
            
            If dgvBooks.Columns.Contains("Title") Then dgvBooks.Columns("Title").AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill
            If dgvBooks.Columns.Contains("Format") Then dgvBooks.Columns("Format").Width = 80
            If dgvBooks.Columns.Contains("Author") Then dgvBooks.Columns("Author").Width = 150
            If dgvBooks.Columns.Contains("Book Category") Then dgvBooks.Columns("Book Category").Width = 125
            If dgvBooks.Columns.Contains("Link Status") Then dgvBooks.Columns("Link Status").Width = 100
            If dgvBooks.Columns.Contains("FilePath") Then
                dgvBooks.Columns("FilePath").HeaderText = "Local PC File Link"
                dgvBooks.Columns("FilePath").Width = 200
            End If
            If dgvBooks.Columns.Contains("ISBN") Then dgvBooks.Columns("ISBN").Width = 110
            
            LoadGridLayout()
            ApplyCatalogFilters(Nothing, EventArgs.Empty)
            
            For Each row As DataGridViewRow In dgvBooks.Rows
                row.Height = If(Program.TouchMode, 50, 30)
            Next
            
            ' Update Stats Cards
            Dim dtBooks = CType(bsBooks.DataSource, DataTable)
            Dim cats As New HashSet(Of String)()
            Dim ebookCount As Integer = 0
            For Each row As DataRow In dtBooks.Rows
                If Not row.IsNull("Book Category") Then
                    Dim catName = row("Book Category").ToString().Trim()
                    If catName <> "" Then cats.Add(catName)
                End If
                Dim fmt As String = If(row.IsNull("Format"), "Physical", row("Format").ToString())
                If Not fmt.Equals("Physical", StringComparison.OrdinalIgnoreCase) Then
                    ebookCount += 1
                End If
            Next
            lblCardBooksVal.Text = dgvBooks.Rows.Count.ToString()
            lblCardEbooksVal.Text = ebookCount.ToString()
            lblCardCatVal.Text = cats.Count.ToString()
            
            If Program.listener IsNot Nothing AndAlso Program.listener.IsListening Then
                lblCardServVal.Text = "Active / Cloud Synced"
                lblCardServVal.ForeColor = Color.FromArgb(76, 175, 80)
            Else
                lblCardServVal.Text = "Supabase Online"
                lblCardServVal.ForeColor = Color.FromArgb(37, 99, 235)
            End If
            
        Catch ex As Exception
            MessageBox.Show("Error loading books: " & ex.Message)
        End Try
    End Sub

    Private Sub dgvBooks_CellFormatting(sender As Object, e As DataGridViewCellFormattingEventArgs)
        If e.RowIndex < 0 OrElse e.Value Is Nothing Then Return
        Dim colName As String = dgvBooks.Columns(e.ColumnIndex).Name
        If colName = "Format" Then
            Dim fmt As String = e.Value.ToString().ToUpper()
            If fmt = "PDF" Then
                e.CellStyle.BackColor = Color.FromArgb(254, 226, 226)
                e.CellStyle.ForeColor = Color.FromArgb(153, 27, 27)
                e.CellStyle.Font = New Font("Segoe UI Semibold", 8.5F, FontStyle.Bold)
            ElseIf fmt = "EPUB" Then
                e.CellStyle.BackColor = Color.FromArgb(209, 250, 229)
                e.CellStyle.ForeColor = Color.FromArgb(6, 95, 70)
                e.CellStyle.Font = New Font("Segoe UI Semibold", 8.5F, FontStyle.Bold)
            ElseIf fmt = "MOBI" OrElse fmt = "AZW3" OrElse fmt = "DJVU" Then
                e.CellStyle.BackColor = Color.FromArgb(219, 234, 254)
                e.CellStyle.ForeColor = Color.FromArgb(30, 64, 175)
                e.CellStyle.Font = New Font("Segoe UI Semibold", 8.5F, FontStyle.Bold)
            End If
        ElseIf colName = "Link Status" Then
            Dim st As String = e.Value.ToString()
            If st = "Linked" Then
                e.CellStyle.ForeColor = Color.FromArgb(22, 101, 52)
                e.CellStyle.Font = New Font("Segoe UI Semibold", 8.5F, FontStyle.Bold)
            ElseIf st.Contains("Broken") Then
                e.CellStyle.BackColor = Color.FromArgb(254, 242, 242)
                e.CellStyle.ForeColor = Color.FromArgb(185, 28, 28)
                e.CellStyle.Font = New Font("Segoe UI Semibold", 8.5F, FontStyle.Bold)
            End If
        End If
    End Sub
    
    Private Sub ApplyCatalogFilters(sender As Object, e As EventArgs)
        If bsBooks.DataSource Is Nothing Then Return
        Dim conditions As New List(Of String)()

        Dim filterText As String = If(txtSearch IsNot Nothing, txtSearch.Text.Trim().Replace("'", "''"), "")
        If Not String.IsNullOrEmpty(filterText) Then
            conditions.Add(String.Format("([Title] LIKE '%{0}%' OR [Author] LIKE '%{0}%' OR [ISBN] LIKE '%{0}%' OR [Book Category] LIKE '%{0}%' OR [FilePath] LIKE '%{0}%')", filterText))
        End If

        If cmbFormatFilter IsNot Nothing AndAlso cmbFormatFilter.SelectedItem IsNot Nothing Then
            Dim fmtSel As String = cmbFormatFilter.SelectedItem.ToString()
            If fmtSel = "All eBooks" Then
                conditions.Add("[Format] <> 'Physical'")
            ElseIf fmtSel = "Broken Links" Then
                conditions.Add("[Link Status] = 'Broken Link'")
            ElseIf fmtSel <> "All Formats" Then
                conditions.Add(String.Format("[Format] = '{0}'", fmtSel.Replace("'", "''")))
            End If
        End If

        bsBooks.Filter = String.Join(" AND ", conditions.ToArray())
        If lblCardBooksVal IsNot Nothing Then
            lblCardBooksVal.Text = dgvBooks.Rows.Count.ToString()
        End If
    End Sub
    
    Private Sub btnAdd_Click(sender As Object, e As EventArgs)
        If Program.IsLocked Then
            MessageBox.Show("Please unlock database editing first.", "Database Locked", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return
        End If
        Using editor As New BookEditorForm(0)
            If editor.ShowDialog() = DialogResult.OK Then
                LoadBooks()
            End If
        End Using
    End Sub
    
    Private Sub btnEdit_Click(sender As Object, e As EventArgs)
        If dgvBooks.SelectedRows.Count = 0 Then
            MessageBox.Show("Please select a book first.", "Selection Required")
            Return
        End If
        Dim bookId As Integer = Convert.ToInt32(dgvBooks.SelectedRows(0).Cells("ID").Value)
        Using editor As New BookEditorForm(bookId)
            If editor.ShowDialog() = DialogResult.OK Then
                LoadBooks()
            End If
        End Using
    End Sub
    
    Private Sub dgvBooks_CellDoubleClick(sender As Object, e As DataGridViewCellEventArgs)
        If e.RowIndex >= 0 Then
            Dim row = CType(dgvBooks.Rows(e.RowIndex).DataBoundItem, DataRowView).Row
            Dim fp As String = If(row.Table.Columns.Contains("FilePath") AndAlso Not row.IsNull("FilePath"), row("FilePath").ToString().Trim(), "")
            If Not String.IsNullOrEmpty(fp) AndAlso File.Exists(fp) Then
                Try
                    Process.Start(fp)
                    Return
                Catch
                End Try
            End If
            Dim bookId As Integer = Convert.ToInt32(dgvBooks.Rows(e.RowIndex).Cells("ID").Value)
            Using editor As New BookEditorForm(bookId)
                If editor.ShowDialog() = DialogResult.OK Then
                    LoadBooks()
                End If
            End Using
        End If
    End Sub

    Private Sub btnOpenBook_Click(sender As Object, e As EventArgs)
        If dgvBooks.SelectedRows.Count = 0 Then
            MessageBox.Show("Please select a book from the list first.", "Open Book", MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return
        End If
        Try
            Dim row = CType(dgvBooks.SelectedRows(0).DataBoundItem, DataRowView).Row
            Dim fp As String = If(row.Table.Columns.Contains("FilePath") AndAlso Not row.IsNull("FilePath"), row("FilePath").ToString().Trim(), "")
            If Not String.IsNullOrEmpty(fp) Then
                If File.Exists(fp) Then
                    Process.Start(fp)
                    Return
                Else
                    If MessageBox.Show("The linked local file could not be found at:" & vbCrLf & fp & vbCrLf & vbCrLf & "Would you like to locate the moved file or run the PC eBook Scanner to auto-relink it?", "Broken Local Link", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) = DialogResult.Yes Then
                        Using ofd As New OpenFileDialog()
                            ofd.Title = "Relocate eBook File for '" & row("Title").ToString() & "'"
                            ofd.Filter = "eBook Files (*.pdf;*.epub;*.mobi;*.azw3;*.djvu)|*.pdf;*.epub;*.mobi;*.azw3;*.djvu|All Files (*.*)|*.*"
                            If ofd.ShowDialog() = DialogResult.OK Then
                                Dim newPath As String = ofd.FileName
                                Dim newHash As String = Program.ComputeFastFileHash(newPath)
                                Dim newSize As Long = (New FileInfo(newPath)).Length
                                Using conn As New OleDbConnection(Program.connString)
                                    conn.Open()
                                    Using cmdU As New OleDbCommand("UPDATE Books SET FilePath = ?, FileHash = ?, FileSizeBytes = ?, LinkStatus = 'Linked' WHERE ID = ?", conn)
                                        cmdU.Parameters.AddWithValue("?", newPath)
                                        cmdU.Parameters.AddWithValue("?", newHash)
                                        cmdU.Parameters.AddWithValue("?", CInt(Math.Min(newSize, Integer.MaxValue)))
                                        cmdU.Parameters.AddWithValue("?", Convert.ToInt32(row("ID")))
                                        cmdU.ExecuteNonQuery()
                                    End Using
                                End Using
                                LoadBooks()
                                Process.Start(newPath)
                            End If
                        End Using
                    End If
                    Return
                End If
            End If

            ' Fallback to ExternalUrl or ReadingUrl
            btnReadOnline_Click(sender, e)
        Catch ex As Exception
            MessageBox.Show("Could not open book: " & ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    Private Sub btnOpenFolder_Click(sender As Object, e As EventArgs)
        If dgvBooks.SelectedRows.Count = 0 Then
            MessageBox.Show("Please select a digital book from the list first.", "Open File Location", MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return
        End If
        Try
            Dim row = CType(dgvBooks.SelectedRows(0).DataBoundItem, DataRowView).Row
            Dim fp As String = If(row.Table.Columns.Contains("FilePath") AndAlso Not row.IsNull("FilePath"), row("FilePath").ToString().Trim(), "")
            If String.IsNullOrEmpty(fp) Then
                MessageBox.Show("This book record does not have a local PC file path linked.", "No Local File Linked", MessageBoxButtons.OK, MessageBoxIcon.Information)
                Return
            End If
            If File.Exists(fp) Then
                Process.Start("explorer.exe", "/select,""" & fp & """")
            Else
                Dim dir As String = Path.GetDirectoryName(fp)
                If Not String.IsNullOrEmpty(dir) AndAlso Directory.Exists(dir) Then
                    Process.Start("explorer.exe", """" & dir & """")
                Else
                    MessageBox.Show("The local file and its parent directory no longer exist:" & vbCrLf & fp, "Broken Link", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                End If
            End If
        Catch ex As Exception
            MessageBox.Show("Could not open file location: " & ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    Private Sub btnScanPcEbooks_Click(sender As Object, e As EventArgs)
        Using scannerDlg As New EbookScannerForm(Me)
            scannerDlg.ShowDialog()
            LoadLibraries()
            LoadBooks()
        End Using
    End Sub
    
    Private Sub btnReadOnline_Click(sender As Object, e As EventArgs)
        If dgvBooks.SelectedRows.Count = 0 Then
            MessageBox.Show("Please select an e-book from the list first.", "Read Online", MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return
        End If
        Try
            Dim row = CType(dgvBooks.SelectedRows(0).DataBoundItem, DataRowView).Row
            Dim url As String = ""
            If row.Table.Columns.Contains("ExternalUrl") AndAlso Not row.IsNull("ExternalUrl") Then
                url = row("ExternalUrl").ToString().Trim()
            End If
            If String.IsNullOrEmpty(url) AndAlso row.Table.Columns.Contains("ReadingUrl") AndAlso Not row.IsNull("ReadingUrl") Then
                url = row("ReadingUrl").ToString().Trim()
            End If
            If String.IsNullOrEmpty(url) Then
                Dim title = row("Title").ToString()
                Dim author = If(row.IsNull("Author"), "", row("Author").ToString())
                url = "https://openlibrary.org/search?q=" & Uri.EscapeDataString(title & " " & author)
            End If
            Process.Start(url)
        Catch ex As Exception
            MessageBox.Show("Could not open reading link: " & ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    Private Sub btnDelete_Click(sender As Object, e As EventArgs)
        If Program.IsLocked Then
            MessageBox.Show("Please unlock database editing first.", "Database Locked", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return
        End If
        If dgvBooks.SelectedRows.Count = 0 Then
            MessageBox.Show("Please select a book first.", "Selection Required")
            Return
        End If
        Dim bookId As Integer = Convert.ToInt32(dgvBooks.SelectedRows(0).Cells("ID").Value)
        Dim title As String = dgvBooks.SelectedRows(0).Cells("Title").Value.ToString()
        If MessageBox.Show(String.Format("Are you sure you want to delete '{0}' from the library catalog? (Your local file on disk will not be deleted.)", title), "Confirm Delete", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) = DialogResult.Yes Then
            Try
                Using conn As New OleDbConnection(Program.connString)
                    conn.Open()
                    Dim cmd As New OleDbCommand("DELETE FROM Books WHERE ID = ?", conn)
                    cmd.Parameters.AddWithValue("?", bookId)
                    cmd.ExecuteNonQuery()
                End Using
                LoadBooks()
            Catch ex As Exception
                MessageBox.Show("Error deleting book: " & ex.Message)
            End Try
        End If
    End Sub
    
    Private Sub btnSidebarLibraries_Click(sender As Object, e As EventArgs)
        Using manager As New LibraryManagerForm()
            manager.ShowDialog()
            LoadLibraries()
        End Using
    End Sub
    
    Private Sub btnSidebarSettings_Click(sender As Object, e As EventArgs)
        Using settingsDlg As New SettingsForm()
            settingsDlg.ShowDialog()
            ThemeManager.ApplyTheme(Me)
            Me.Font = New Font("Segoe UI", Program.BaseFontSize)
            LoadLibraries()
            LoadBooks()
        End Using
    End Sub
    
    Private Sub btnSidebarLock_Click(sender As Object, e As EventArgs)
        Program.IsLocked = Not Program.IsLocked
        UpdateLockStatus()
        If Program.IsLocked Then
            MessageBox.Show("Database editing locked.", "Locked", MessageBoxButtons.OK, MessageBoxIcon.Information)
        Else
            MessageBox.Show("Database editing unlocked.", "Unlocked", MessageBoxButtons.OK, MessageBoxIcon.Information)
        End If
    End Sub

    Private Sub btnSidebarTouch_Click(sender As Object, e As EventArgs)
        Program.TouchMode = Not Program.TouchMode
        Program.SaveSetting("TouchMode", If(Program.TouchMode, "True", "False"))
        ApplyTouchMode()
        If Program.TouchMode Then
            MessageBox.Show("Touch Screen UI enabled! Rows, action buttons, and touch targets are now enlarged for finger touch.", "Touch Mode ON", MessageBoxButtons.OK, MessageBoxIcon.Information)
        Else
            MessageBox.Show("Mouse / Compact UI restored.", "Touch Mode OFF", MessageBoxButtons.OK, MessageBoxIcon.Information)
        End If
    End Sub

    Private Sub ApplyTouchMode()
        If btnSidebarTouch Is Nothing Then Return
        Dim actionButtons() As Button = {btnAdd, btnEdit, btnDelete, btnOpenBook, btnOpenFolder, btnScanPcEbooks, btnReadOnline}
        If Program.TouchMode Then
            btnSidebarTouch.Text = "  🖐️ Touch UI: ON"
            btnSidebarTouch.BackColor = Color.FromArgb(2, 119, 189)
            btnSidebarTouch.ForeColor = Color.White
            pnlGridActions.Height = 56
            For Each b As Button In actionButtons
                If b IsNot Nothing Then
                    b.Height = 40
                    b.Top = 8
                End If
            Next
            dgvBooks.RowTemplate.Height = 50
            dgvBooks.ColumnHeadersHeight = 44
            dgvBooks.DefaultCellStyle.Font = New Font("Segoe UI", 11.5F)
            dgvBooks.ColumnHeadersDefaultCellStyle.Font = New Font("Segoe UI Semibold", 10.5F, FontStyle.Bold)
            For Each row As DataGridViewRow In dgvBooks.Rows
                row.Height = 50
            Next
        Else
            btnSidebarTouch.Text = "  🖐️ Touch UI: OFF"
            btnSidebarTouch.BackColor = Color.FromArgb(48, 58, 73)
            btnSidebarTouch.ForeColor = Color.White
            pnlGridActions.Height = 45
            For Each b As Button In actionButtons
                If b IsNot Nothing Then
                    b.Height = 30
                    b.Top = 8
                End If
            Next
            dgvBooks.RowTemplate.Height = 30
            dgvBooks.ColumnHeadersHeight = 32
            dgvBooks.DefaultCellStyle.Font = New Font("Segoe UI", 9.5F)
            dgvBooks.ColumnHeadersDefaultCellStyle.Font = New Font("Segoe UI Semibold", 9.0F, FontStyle.Bold)
            For Each row As DataGridViewRow In dgvBooks.Rows
                row.Height = 30
            Next
        End If
    End Sub
    
    Private Sub btnSidebarLogout_Click(sender As Object, e As EventArgs)
        If MessageBox.Show("Are you sure you want to sign out?", "Confirm Sign Out", MessageBoxButtons.YesNo, MessageBoxIcon.Question) = DialogResult.Yes Then
            Program.LogoutRequested = True
            Me.Close()
        End If
    End Sub
    
    Private Sub UpdateLockStatus()
        If Program.IsLocked Then
            btnSidebarLock.Text = "  🔒 Locked"
            btnSidebarLock.BackColor = Color.FromArgb(198, 40, 40)
            btnSidebarLock.ForeColor = Color.White
        Else
            btnSidebarLock.Text = "  🔓 Unlocked"
            btnSidebarLock.BackColor = Color.FromArgb(46, 125, 50)
            btnSidebarLock.ForeColor = Color.White
        End If
    End Sub
    
    Private Sub SaveGridLayout()
        Try
            Dim orderData As New List(Of String)()
            For Each col As DataGridViewColumn In dgvBooks.Columns
                orderData.Add(col.Name & ":" & col.DisplayIndex & ":" & col.Width & ":" & col.Visible)
            Next
            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "grid_layout.txt"), String.Join("|", orderData.ToArray()))
            
            Dim w As Integer = Me.Width
            Dim h As Integer = Me.Height
            If Me.WindowState = FormWindowState.Minimized OrElse Me.WindowState = FormWindowState.Maximized Then
                w = Me.RestoreBounds.Width
                h = Me.RestoreBounds.Height
            End If
            If w >= 800 AndAlso h >= 500 Then
                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "window_size.txt"), w & "," & h)
            End If
        Catch
        End Try
    End Sub

    Private Sub LoadWindowSize()
        Try
            Dim sizeFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "window_size.txt")
            If File.Exists(sizeFile) Then
                Dim sz = File.ReadAllText(sizeFile).Split(","c)
                If sz.Length = 2 Then
                    Dim w = CInt(sz(0))
                    Dim h = CInt(sz(1))
                    If w >= 800 AndAlso h >= 500 Then
                        Me.Size = New Size(w, h)
                    Else
                        Me.Size = New Size(1180, 700)
                    End If
                End If
            End If
        Catch
        End Try
    End Sub

    Private Sub LoadGridLayout()
        Try
            Dim layoutFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "grid_layout.txt")
            If File.Exists(layoutFile) Then
                Dim data = File.ReadAllText(layoutFile).Split("|"c)
                For Each item In data
                    Dim parts = item.Split(":"c)
                    If parts.Length = 4 AndAlso dgvBooks.Columns.Contains(parts(0)) Then
                        Dim col = dgvBooks.Columns(parts(0))
                        col.DisplayIndex = CInt(parts(1))
                        col.Width = CInt(parts(2))
                        col.Visible = CBool(parts(3))
                    End If
                Next
            End If
        Catch
        End Try
    End Sub
    
    Private Sub MainForm_FormClosing(sender As Object, e As FormClosingEventArgs)
        SaveGridLayout()
    End Sub
End Class

' ======================================================================
' CLASS: CategoryItem
' Description: Key-value pair container for ComboBox.
' ======================================================================
Public Class CategoryItem
    Public Property CatID As Integer
    Public Property CategoryName As String
    Public Sub New(id As Integer, name As String)
        Me.CatID = id
        Me.CategoryName = name
    End Sub
    Public Overrides Function ToString() As String
        Return CategoryName
    End Function
End Class
' ======================================================================
' CLASS: EbookScannerForm
' Description: PC eBook Scanner & Local Digital Library Link Manager
' Supports multi-folder & full-drive scanning for .pdf, .epub, .mobi, .azw3, .djvu,
' smart noise filtering, SHA-256 auto-relinking, hybrid metadata/AI categorization,
' optional central folder copy/move, and Supabase Cloud synchronization.
' ======================================================================
Public Class EbookScannerForm
    Inherits Form
    Private _parentForm As MainForm

    ' Saved Searches & Resumable Scan State
    Private cmbSavedSearches As ComboBox
    Private btnSaveSearch As Button
    Private btnLoadSearch As Button
    Private btnDeleteSearch As Button
    Private btnResumeScan As Button

    Private _isScanning As Boolean = False
    Private _pauseRequested As Boolean = False
    Private _pendingDirs As New List(Of KeyValuePair(Of String, String))()
    Private _pendingFiles As New List(Of KeyValuePair(Of String, String))()
    Private _completedDirs As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
    Private _currentSessionStatus As String = "Idle"

    ' Left Configuration Panel Controls
    Private lstFolders As ListBox
    Private btnAddFolder As Button
    Private btnRemoveFolder As Button
    Private btnAddDefaultFolders As Button
    Private chkScanAllDrives As CheckBox

    Private chkPdf As CheckBox
    Private chkEpub As CheckBox
    Private chkMobi As CheckBox
    Private chkAzw3 As CheckBox
    Private chkDjvu As CheckBox

    Private numMinSizeKb As NumericUpDown
    Private txtExcludeKeywords As TextBox
    Private cmbTargetLibrary As ComboBox
    Private chkConsolidateFiles As CheckBox
    Private cmbConsolidateMode As ComboBox
    Private chkSyncSupabase As CheckBox

    ' Top Action Bar Controls
    Private btnStartScan As Button
    Private btnVerifyExistingLinks As Button
    Private btnAiEnrichSelected As Button
    Private lblScanSummary As Label
    Private pbScan As ProgressBar

    ' Main Interactive Preview Grid
    Private dgvPreview As DataGridView
    Private dtPreview As DataTable

    ' Footer Controls
    Private btnSelectAllNew As Button
    Private btnUnselectAll As Button
    Private btnOpenSelectedPreview As Button
    Private btnOpenFolderPreview As Button
    Private btnCopySelectedToFolder As Button
    Private btnImportSelected As Button
    Private btnClose As Button

    Public Sub New(parent As MainForm)
        _parentForm = parent
        InitializeComponent()
        LoadSavedFoldersAndLibraries()
        RefreshSavedSearchesDropdown()
        TryAutoLoadCheckpointIndicator()
        ThemeManager.ApplyTheme(Me)
    End Sub

    Private Sub InitializeComponent()
        Me.Text = "PC eBook Scanner & Digital Library Link Manager"
        Me.Size = New Size(1160, 720)
        Me.MinimumSize = New Size(980, 620)
        Me.StartPosition = FormStartPosition.CenterParent
        Me.Font = New Font("Segoe UI", Program.BaseFontSize)

        ' Top Action Header
        Dim pnlTop As New Panel() With {
            .Name = "pnlTopBanner",
            .Dock = DockStyle.Top,
            .Height = 68,
            .Width = 1144,
            .BackColor = Color.FromArgb(30, 41, 59),
            .Padding = New Padding(16, 10, 16, 10)
        }
        Me.Controls.Add(pnlTop)

        Dim lblHeader As New Label() With {
            .Text = "🔍 PC eBook Scanner & Link Updater",
            .ForeColor = Color.White,
            .Font = New Font("Segoe UI Semibold", 13.0F, FontStyle.Bold),
            .Location = New Point(16, 10),
            .AutoSize = True
        }
        pnlTop.Controls.Add(lblHeader)

        lblScanSummary = New Label() With {
            .Text = "Select folders or drives on the left, then click 'Scan PC' or load a saved search / checkpoint.",
            .ForeColor = Color.FromArgb(148, 163, 184),
            .Font = New Font("Segoe UI", 8.5F),
            .Location = New Point(18, 38),
            .MaximumSize = New Size(470, 0),
            .AutoSize = True
        }
        pnlTop.Controls.Add(lblScanSummary)

        btnStartScan = New Button() With {
            .Text = "🚀 Scan PC",
            .Location = New Point(pnlTop.ClientSize.Width - 650, 16),
            .Width = 135,
            .Height = 36,
            .Anchor = AnchorStyles.Top Or AnchorStyles.Right,
            .BackColor = Color.FromArgb(37, 99, 235),
            .ForeColor = Color.White,
            .FlatStyle = FlatStyle.Flat,
            .Font = New Font("Segoe UI Semibold", 9.0F, FontStyle.Bold),
            .Cursor = Cursors.Hand
        }
        btnStartScan.FlatAppearance.BorderSize = 0
        AddHandler btnStartScan.Click, AddressOf btnStartScan_Click
        pnlTop.Controls.Add(btnStartScan)

        btnResumeScan = New Button() With {
            .Text = "▶ Resume Scan",
            .Location = New Point(pnlTop.ClientSize.Width - 507, 16),
            .Width = 145,
            .Height = 36,
            .Anchor = AnchorStyles.Top Or AnchorStyles.Right,
            .BackColor = Color.FromArgb(217, 119, 6),
            .ForeColor = Color.White,
            .FlatStyle = FlatStyle.Flat,
            .Font = New Font("Segoe UI Semibold", 9.0F, FontStyle.Bold),
            .Cursor = Cursors.Hand,
            .Enabled = False
        }
        btnResumeScan.FlatAppearance.BorderSize = 0
        AddHandler btnResumeScan.Click, AddressOf btnResumeScan_Click
        pnlTop.Controls.Add(btnResumeScan)

        btnVerifyExistingLinks = New Button() With {
            .Text = "🔗 Verify Links",
            .Location = New Point(pnlTop.ClientSize.Width - 354, 16),
            .Width = 155,
            .Height = 36,
            .Anchor = AnchorStyles.Top Or AnchorStyles.Right,
            .BackColor = Color.FromArgb(13, 148, 136),
            .ForeColor = Color.White,
            .FlatStyle = FlatStyle.Flat,
            .Font = New Font("Segoe UI Semibold", 9.0F, FontStyle.Bold),
            .Cursor = Cursors.Hand
        }
        btnVerifyExistingLinks.FlatAppearance.BorderSize = 0
        AddHandler btnVerifyExistingLinks.Click, AddressOf btnVerifyExistingLinks_Click
        pnlTop.Controls.Add(btnVerifyExistingLinks)

        btnAiEnrichSelected = New Button() With {
            .Text = "✨ Enrich (Online/AI)",
            .Location = New Point(pnlTop.ClientSize.Width - 191, 16),
            .Width = 175,
            .Height = 36,
            .Anchor = AnchorStyles.Top Or AnchorStyles.Right,
            .BackColor = Color.FromArgb(124, 58, 237),
            .ForeColor = Color.White,
            .FlatStyle = FlatStyle.Flat,
            .Font = New Font("Segoe UI Semibold", 8.5F, FontStyle.Bold),
            .Cursor = Cursors.Hand
        }
        btnAiEnrichSelected.FlatAppearance.BorderSize = 0
        AddHandler btnAiEnrichSelected.Click, AddressOf btnAiEnrichSelected_Click
        pnlTop.Controls.Add(btnAiEnrichSelected)

        ' Left Settings Sidebar (Scrollable to fit Saved Searches + all scanner options cleanly)
        Dim pnlLeft As New Panel() With {
            .Dock = DockStyle.Left,
            .Width = 295,
            .Padding = New Padding(12),
            .AutoScroll = True,
            .AutoScrollMargin = New Size(0, 14),
            .BorderStyle = BorderStyle.FixedSingle
        }
        Me.Controls.Add(pnlLeft)

        ' Saved Searches & Resume Section
        Dim lblSavedSearches As New Label() With {
            .Text = "SAVED SEARCHES & RESUME",
            .Font = New Font("Segoe UI Semibold", 8.5F, FontStyle.Bold),
            .Location = New Point(12, 10),
            .AutoSize = True
        }
        pnlLeft.Controls.Add(lblSavedSearches)

        cmbSavedSearches = New ComboBox() With {
            .Location = New Point(12, 30),
            .Width = 252,
            .DropDownStyle = ComboBoxStyle.DropDownList
        }
        pnlLeft.Controls.Add(cmbSavedSearches)

        btnSaveSearch = New Button() With {
            .Text = "💾 Save",
            .Location = New Point(12, 58),
            .Width = 82,
            .Height = 26,
            .FlatStyle = FlatStyle.Flat,
            .BackColor = Color.FromArgb(37, 99, 235),
            .ForeColor = Color.White,
            .Font = New Font("Segoe UI", 8.0F, FontStyle.Bold)
        }
        btnSaveSearch.FlatAppearance.BorderSize = 0
        AddHandler btnSaveSearch.Click, AddressOf btnSaveSearch_Click
        pnlLeft.Controls.Add(btnSaveSearch)

        btnLoadSearch = New Button() With {
            .Text = "📂 Load",
            .Location = New Point(98, 58),
            .Width = 82,
            .Height = 26,
            .FlatStyle = FlatStyle.Flat,
            .BackColor = Color.FromArgb(13, 148, 136),
            .ForeColor = Color.White,
            .Font = New Font("Segoe UI", 8.0F, FontStyle.Bold)
        }
        btnLoadSearch.FlatAppearance.BorderSize = 0
        AddHandler btnLoadSearch.Click, AddressOf btnLoadSearch_Click
        pnlLeft.Controls.Add(btnLoadSearch)

        btnDeleteSearch = New Button() With {
            .Text = "🗑 Delete",
            .Location = New Point(184, 58),
            .Width = 80,
            .Height = 26,
            .FlatStyle = FlatStyle.Flat,
            .BackColor = Color.FromArgb(198, 40, 40),
            .ForeColor = Color.White,
            .Font = New Font("Segoe UI", 8.0F, FontStyle.Bold)
        }
        btnDeleteSearch.FlatAppearance.BorderSize = 0
        AddHandler btnDeleteSearch.Click, AddressOf btnDeleteSearch_Click
        pnlLeft.Controls.Add(btnDeleteSearch)

        Dim lblFolders As New Label() With {
            .Text = "1. FOLDERS TO SCAN",
            .Font = New Font("Segoe UI Semibold", 8.5F, FontStyle.Bold),
            .Location = New Point(12, 104),
            .AutoSize = True
        }
        pnlLeft.Controls.Add(lblFolders)

        lstFolders = New ListBox() With {
            .Location = New Point(12, 124),
            .Width = 252,
            .Height = 96,
            .HorizontalScrollbar = True
        }
        pnlLeft.Controls.Add(lstFolders)

        btnAddFolder = New Button() With {
            .Text = "➕ Add...",
            .Location = New Point(12, 224),
            .Width = 92,
            .Height = 27,
            .FlatStyle = FlatStyle.Flat,
            .BackColor = Color.FromArgb(46, 125, 50),
            .ForeColor = Color.White,
            .Font = New Font("Segoe UI", 8.0F, FontStyle.Bold)
        }
        btnAddFolder.FlatAppearance.BorderSize = 0
        AddHandler btnAddFolder.Click, AddressOf btnAddFolder_Click
        pnlLeft.Controls.Add(btnAddFolder)

        btnRemoveFolder = New Button() With {
            .Text = "✖ Remove",
            .Location = New Point(108, 224),
            .Width = 72,
            .Height = 27,
            .FlatStyle = FlatStyle.Flat,
            .BackColor = Color.FromArgb(198, 40, 40),
            .ForeColor = Color.White,
            .Font = New Font("Segoe UI", 8.0F, FontStyle.Bold)
        }
        btnRemoveFolder.FlatAppearance.BorderSize = 0
        AddHandler btnRemoveFolder.Click, AddressOf btnRemoveFolder_Click
        pnlLeft.Controls.Add(btnRemoveFolder)

        btnAddDefaultFolders = New Button() With {
            .Text = "↺ Defaults",
            .Location = New Point(184, 224),
            .Width = 80,
            .Height = 27,
            .FlatStyle = FlatStyle.Flat,
            .BackColor = Color.FromArgb(100, 116, 139),
            .ForeColor = Color.White,
            .Font = New Font("Segoe UI", 8.0F, FontStyle.Bold)
        }
        btnAddDefaultFolders.FlatAppearance.BorderSize = 0
        AddHandler btnAddDefaultFolders.Click, AddressOf btnAddDefaultFolders_Click
        pnlLeft.Controls.Add(btnAddDefaultFolders)

        chkScanAllDrives = New CheckBox() With {
            .Text = "Scan all local drives (skip Windows/System)",
            .Location = New Point(12, 255),
            .Width = 252,
            .Font = New Font("Segoe UI", 8.5F)
        }
        pnlLeft.Controls.Add(chkScanAllDrives)

        ' Formats Section
        Dim lblFormats As New Label() With {
            .Text = "2. E-BOOK FORMATS",
            .Font = New Font("Segoe UI Semibold", 8.5F, FontStyle.Bold),
            .Location = New Point(12, 286),
            .AutoSize = True
        }
        pnlLeft.Controls.Add(lblFormats)

        chkPdf = New CheckBox() With {.Text = "PDF (.pdf)", .Checked = True, .Location = New Point(14, 306), .Width = 84}
        chkEpub = New CheckBox() With {.Text = "EPUB (.epub)", .Checked = True, .Location = New Point(100, 306), .Width = 94}
        chkDjvu = New CheckBox() With {.Text = "DJVU (.djvu)", .Checked = True, .Location = New Point(196, 306), .Width = 72}
        chkMobi = New CheckBox() With {.Text = "MOBI (.mobi)", .Checked = True, .Location = New Point(14, 330), .Width = 84}
        chkAzw3 = New CheckBox() With {.Text = "AZW3 (.azw3)", .Checked = True, .Location = New Point(100, 330), .Width = 94}
        pnlLeft.Controls.AddRange(New Control() {chkPdf, chkEpub, chkDjvu, chkMobi, chkAzw3})

        ' Smart Filter Rules
        Dim lblFilters As New Label() With {
            .Text = "3. SMART NOISE FILTERS",
            .Font = New Font("Segoe UI Semibold", 8.5F, FontStyle.Bold),
            .Location = New Point(12, 362),
            .AutoSize = True
        }
        pnlLeft.Controls.Add(lblFilters)

        Dim lblMinSize As New Label() With {
            .Text = "Min File Size (KB):",
            .Location = New Point(12, 386),
            .AutoSize = True
        }
        pnlLeft.Controls.Add(lblMinSize)

        numMinSizeKb = New NumericUpDown() With {
            .Location = New Point(140, 383),
            .Width = 100,
            .Minimum = 0,
            .Maximum = 500000,
            .Value = 150,
            .Increment = 50
        }
        pnlLeft.Controls.Add(numMinSizeKb)

        Dim lblExclude As New Label() With {
            .Text = "Skip filenames containing (comma-sep):",
            .Location = New Point(12, 414),
            .AutoSize = True
        }
        pnlLeft.Controls.Add(lblExclude)

        txtExcludeKeywords = New TextBox() With {
            .Text = "invoice, receipt, statement, syllabus, payslip, setup, install, manual_driver",
            .Location = New Point(12, 434),
            .Width = 252
        }
        pnlLeft.Controls.Add(txtExcludeKeywords)

        ' Target Library & File Management
        Dim lblTarget As New Label() With {
            .Text = "4. LIBRARY & FILE HANDLING",
            .Font = New Font("Segoe UI Semibold", 8.5F, FontStyle.Bold),
            .Location = New Point(12, 470),
            .AutoSize = True
        }
        pnlLeft.Controls.Add(lblTarget)

        Dim lblTargetLib As New Label() With {
            .Text = "Import into Library:",
            .Location = New Point(12, 492),
            .AutoSize = True
        }
        pnlLeft.Controls.Add(lblTargetLib)

        cmbTargetLibrary = New ComboBox() With {
            .Location = New Point(12, 512),
            .Width = 252,
            .DropDownStyle = ComboBoxStyle.DropDown
        }
        pnlLeft.Controls.Add(cmbTargetLibrary)

        chkConsolidateFiles = New CheckBox() With {
            .Text = "Consolidate files into central eBooks folder",
            .Location = New Point(12, 544),
            .Width = 252,
            .Checked = False
        }
        AddHandler chkConsolidateFiles.CheckedChanged, Sub() cmbConsolidateMode.Enabled = chkConsolidateFiles.Checked
        pnlLeft.Controls.Add(chkConsolidateFiles)

        cmbConsolidateMode = New ComboBox() With {
            .Location = New Point(12, 568),
            .Width = 252,
            .DropDownStyle = ComboBoxStyle.DropDownList,
            .Enabled = False
        }
        cmbConsolidateMode.Items.AddRange(New String() {"Copy files to My K Library\eBooks\<Category>", "Move files to My K Library\eBooks\<Category>"})
        cmbConsolidateMode.SelectedIndex = 0
        pnlLeft.Controls.Add(cmbConsolidateMode)

        chkSyncSupabase = New CheckBox() With {
            .Text = "Sync imported records to Supabase Cloud",
            .Location = New Point(12, 602),
            .Width = 252,
            .Checked = True
        }
        pnlLeft.Controls.Add(chkSyncSupabase)

        pbScan = New ProgressBar() With {
            .Location = New Point(12, 634),
            .Width = 252,
            .Height = 18,
            .Style = ProgressBarStyle.Continuous
        }
        pnlLeft.Controls.Add(pbScan)

        ' Footer Bar
        Dim pnlFooter As New Panel() With {
            .Dock = DockStyle.Bottom,
            .Height = 52,
            .Width = 1144,
            .BackColor = Color.FromArgb(241, 245, 249),
            .Padding = New Padding(12, 8, 12, 8)
        }
        Me.Controls.Add(pnlFooter)

        btnSelectAllNew = New Button() With {
            .Text = "☑ Check New",
            .Location = New Point(10, 10),
            .Width = 105,
            .Height = 32,
            .FlatStyle = FlatStyle.Flat,
            .BackColor = Color.FromArgb(71, 85, 105),
            .ForeColor = Color.White
        }
        btnSelectAllNew.FlatAppearance.BorderSize = 0
        AddHandler btnSelectAllNew.Click, AddressOf btnSelectAllNew_Click
        pnlFooter.Controls.Add(btnSelectAllNew)

        btnUnselectAll = New Button() With {
            .Text = "☐ Uncheck",
            .Location = New Point(120, 10),
            .Width = 90,
            .Height = 32,
            .FlatStyle = FlatStyle.Flat,
            .BackColor = Color.FromArgb(100, 116, 139),
            .ForeColor = Color.White
        }
        btnUnselectAll.FlatAppearance.BorderSize = 0
        AddHandler btnUnselectAll.Click, AddressOf btnUnselectAll_Click
        pnlFooter.Controls.Add(btnUnselectAll)

        btnOpenSelectedPreview = New Button() With {
            .Text = "📖 Open File",
            .Location = New Point(215, 10),
            .Width = 105,
            .Height = 32,
            .FlatStyle = FlatStyle.Flat,
            .BackColor = Color.FromArgb(13, 148, 136),
            .ForeColor = Color.White
        }
        btnOpenSelectedPreview.FlatAppearance.BorderSize = 0
        AddHandler btnOpenSelectedPreview.Click, AddressOf btnOpenSelectedPreview_Click
        pnlFooter.Controls.Add(btnOpenSelectedPreview)

        btnOpenFolderPreview = New Button() With {
            .Text = "📂 Explorer",
            .Location = New Point(325, 10),
            .Width = 100,
            .Height = 32,
            .FlatStyle = FlatStyle.Flat,
            .BackColor = Color.FromArgb(71, 85, 105),
            .ForeColor = Color.White
        }
        btnOpenFolderPreview.FlatAppearance.BorderSize = 0
        AddHandler btnOpenFolderPreview.Click, AddressOf btnOpenFolderPreview_Click
        pnlFooter.Controls.Add(btnOpenFolderPreview)

        btnCopySelectedToFolder = New Button() With {
            .Text = "📁 Copy Selected to Folder...",
            .Location = New Point(432, 10),
            .Width = 180,
            .Height = 32,
            .FlatStyle = FlatStyle.Flat,
            .BackColor = Color.FromArgb(37, 99, 235),
            .ForeColor = Color.White,
            .Font = New Font("Segoe UI Semibold", 8.5F, FontStyle.Bold),
            .Cursor = Cursors.Hand
        }
        btnCopySelectedToFolder.FlatAppearance.BorderSize = 0
        AddHandler btnCopySelectedToFolder.Click, AddressOf btnCopySelectedToFolder_Click
        pnlFooter.Controls.Add(btnCopySelectedToFolder)

        btnImportSelected = New Button() With {
            .Text = "💾 Import / Update Checked",
            .Location = New Point(pnlFooter.ClientSize.Width - 345, 10),
            .Width = 245,
            .Height = 32,
            .Anchor = AnchorStyles.Top Or AnchorStyles.Right,
            .FlatStyle = FlatStyle.Flat,
            .BackColor = Color.FromArgb(22, 163, 74),
            .ForeColor = Color.White,
            .Font = New Font("Segoe UI Semibold", 9.0F, FontStyle.Bold)
        }
        btnImportSelected.FlatAppearance.BorderSize = 0
        AddHandler btnImportSelected.Click, AddressOf btnImportSelected_Click
        pnlFooter.Controls.Add(btnImportSelected)

        btnClose = New Button() With {
            .Text = "Close",
            .Location = New Point(pnlFooter.ClientSize.Width - 92, 10),
            .Width = 80,
            .Height = 32,
            .Anchor = AnchorStyles.Top Or AnchorStyles.Right,
            .FlatStyle = FlatStyle.Flat,
            .BackColor = Color.FromArgb(120, 144, 156),
            .ForeColor = Color.White
        }
        btnClose.FlatAppearance.BorderSize = 0
        AddHandler btnClose.Click, Sub() Me.Close()
        pnlFooter.Controls.Add(btnClose)

        ' Main Preview DataGrid
        Dim pnlGridWrap As New Panel() With {
            .Dock = DockStyle.Fill,
            .Padding = New Padding(10)
        }
        Me.Controls.Add(pnlGridWrap)

        pnlTop.SendToBack()
        pnlFooter.SendToBack()
        pnlLeft.SendToBack()
        pnlGridWrap.BringToFront()

        dgvPreview = New DataGridView() With {
            .Dock = DockStyle.Fill,
            .AllowUserToAddRows = False,
            .AllowUserToDeleteRows = False,
            .SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            .BackgroundColor = Color.White,
            .BorderStyle = BorderStyle.FixedSingle,
            .RowHeadersVisible = False,
            .EnableHeadersVisualStyles = False
        }
        dgvPreview.RowTemplate.Height = 28
        dgvPreview.ColumnHeadersHeight = 32
        AddHandler dgvPreview.CellFormatting, AddressOf dgvPreview_CellFormatting
        pnlGridWrap.Controls.Add(dgvPreview)

        InitPreviewDataTable()
    End Sub

    Private Sub InitPreviewDataTable()
        dtPreview = New DataTable()
        dtPreview.Columns.Add("Import", GetType(Boolean))
        dtPreview.Columns.Add("Status", GetType(String))
        dtPreview.Columns.Add("Format", GetType(String))
        dtPreview.Columns.Add("Title", GetType(String))
        dtPreview.Columns.Add("Author", GetType(String))
        dtPreview.Columns.Add("Category", GetType(String))
        dtPreview.Columns.Add("ISBN", GetType(String))
        dtPreview.Columns.Add("Size", GetType(Double))
        dtPreview.Columns.Add("FilePath", GetType(String))
        dtPreview.Columns.Add("FileHash", GetType(String))
        dtPreview.Columns.Add("FileSizeBytes", GetType(Long))
        dtPreview.Columns.Add("ExistingBookID", GetType(Integer))

        dgvPreview.DataSource = dtPreview
        dgvPreview.Columns("Import").Width = 55
        dgvPreview.Columns("Status").Width = 135
        dgvPreview.Columns("Status").ReadOnly = True
        dgvPreview.Columns("Format").Width = 65
        dgvPreview.Columns("Format").ReadOnly = True
        dgvPreview.Columns("Title").Width = 220
        dgvPreview.Columns("Author").Width = 140
        dgvPreview.Columns("Category").Width = 130
        dgvPreview.Columns("ISBN").Width = 105
        dgvPreview.Columns("Size").Width = 85
        dgvPreview.Columns("Size").ReadOnly = True
        dgvPreview.Columns("Size").DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight
        dgvPreview.Columns("FilePath").AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill
        dgvPreview.Columns("FilePath").ReadOnly = True
        dgvPreview.Columns("FileHash").Visible = False
        dgvPreview.Columns("FileSizeBytes").Visible = False
        dgvPreview.Columns("ExistingBookID").Visible = False
    End Sub

    Private Sub LoadSavedFoldersAndLibraries()
        lstFolders.Items.Clear()
        Dim savedFolders As String = Program.GetSetting("ScannerFolders", "")
        If Not String.IsNullOrEmpty(savedFolders) Then
            For Each f In savedFolders.Split("|"c)
                If Not String.IsNullOrEmpty(f.Trim()) Then
                    lstFolders.Items.Add(f.Trim())
                End If
            Next
        End If
        If lstFolders.Items.Count = 0 Then
            AddDefaultUserFolders()
        End If

        cmbTargetLibrary.Items.Clear()
        Try
            Using conn As New OleDbConnection(Program.connString)
                conn.Open()
                Dim cmd As New OleDbCommand("SELECT LibName FROM Libraries ORDER BY LibName", conn)
                Using reader = cmd.ExecuteReader()
                    While reader.Read()
                        cmbTargetLibrary.Items.Add(reader("LibName").ToString())
                    End While
                End Using
            End Using
        Catch
        End Try
        If Not cmbTargetLibrary.Items.Contains("Digital Library") Then
            cmbTargetLibrary.Items.Add("Digital Library")
        End If
        cmbTargetLibrary.Text = Program.currentLibrary
    End Sub

    Private Sub AddDefaultUserFolders()
        lstFolders.Items.Clear()
        Dim docs As String = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        Dim desk As String = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
        Dim userProf As String = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
        Dim downloads As String = Path.Combine(userProf, "Downloads")

        If Directory.Exists(docs) Then lstFolders.Items.Add(docs)
        If Directory.Exists(downloads) Then lstFolders.Items.Add(downloads)
        If Directory.Exists(desk) Then lstFolders.Items.Add(desk)
        SaveFoldersSetting()
    End Sub

    Private Sub SaveFoldersSetting()
        Dim list As New List(Of String)()
        For Each item In lstFolders.Items
            list.Add(item.ToString())
        Next
        Program.SaveSetting("ScannerFolders", String.Join("|", list.ToArray()))
    End Sub

    Private Sub btnAddFolder_Click(sender As Object, e As EventArgs)
        Using fbd As New FolderBrowserDialog()
            fbd.Description = "Select a folder on your PC to scan for digital books (.pdf, .epub, .mobi, .azw3, .djvu):"
            If fbd.ShowDialog() = DialogResult.OK Then
                If Not lstFolders.Items.Contains(fbd.SelectedPath) Then
                    lstFolders.Items.Add(fbd.SelectedPath)
                    SaveFoldersSetting()
                End If
            End If
        End Using
    End Sub

    Private Sub btnRemoveFolder_Click(sender As Object, e As EventArgs)
        If lstFolders.SelectedIndex >= 0 Then
            lstFolders.Items.RemoveAt(lstFolders.SelectedIndex)
            SaveFoldersSetting()
        End If
    End Sub

    Private Sub btnAddDefaultFolders_Click(sender As Object, e As EventArgs)
        AddDefaultUserFolders()
    End Sub

    ' Load existing books map by FilePath and FileHash so we can detect Already Linked vs Moved vs New
    Private Sub LoadExistingLibraryIndex(ByRef byPath As Dictionary(Of String, Integer), ByRef byHash As Dictionary(Of String, Integer))
        byPath = New Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)
        byHash = New Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)
        Try
            Using conn As New OleDbConnection(Program.connString)
                conn.Open()
                Dim cmd As New OleDbCommand("SELECT ID, FilePath, FileHash FROM Books", conn)
                Using reader = cmd.ExecuteReader()
                    While reader.Read()
                        Dim bid As Integer = Convert.ToInt32(reader("ID"))
                        If reader("FilePath") IsNot DBNull.Value Then
                            Dim fp As String = reader("FilePath").ToString().Trim()
                            If Not String.IsNullOrEmpty(fp) AndAlso Not byPath.ContainsKey(fp) Then
                                byPath.Add(fp, bid)
                            End If
                        End If
                        If reader("FileHash") IsNot DBNull.Value Then
                            Dim fh As String = reader("FileHash").ToString().Trim()
                            If Not String.IsNullOrEmpty(fh) AndAlso Not byHash.ContainsKey(fh) Then
                                byHash.Add(fh, bid)
                            End If
                        End If
                    End While
                End Using
            End Using
        Catch
        End Try
    End Sub

    Private Sub btnStartScan_Click(sender As Object, e As EventArgs)
        If _isScanning Then
            _pauseRequested = True
            btnStartScan.Enabled = False
            lblScanSummary.Text = "Pausing scan and saving checkpoint..."
            Return
        End If
        ExecuteScanWorkflow(False)
    End Sub

    Private Sub btnResumeScan_Click(sender As Object, e As EventArgs)
        If _isScanning Then Return
        If _pendingDirs.Count = 0 AndAlso _pendingFiles.Count = 0 Then
            MessageBox.Show("There are no pending folders or files queued to resume.", "Nothing to Resume", MessageBoxButtons.OK, MessageBoxIcon.Information)
            UpdateResumeButtonState()
            Return
        End If

        Dim distinctRoots As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each kv In _pendingDirs
            If Not String.IsNullOrEmpty(kv.Key) Then distinctRoots.Add(kv.Key)
        Next
        For Each kv In _pendingFiles
            If Not String.IsNullOrEmpty(kv.Key) Then distinctRoots.Add(kv.Key)
        Next

        Dim onlineCount As Integer = 0
        Dim offlineList As New List(Of String)()
        For Each rt In distinctRoots
            If IsLocationOnline(rt) Then
                onlineCount += 1
            Else
                offlineList.Add(rt)
            End If
        Next

        If onlineCount = 0 Then
            MessageBox.Show("All remaining queued search locations are still offline:" & vbCrLf & vbCrLf &
                            String.Join(vbCrLf, offlineList.ToArray()) & vbCrLf & vbCrLf &
                            "Please reconnect the drive / network share and try Resume again.",
                            "Locations Still Offline", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return
        End If

        ExecuteScanWorkflow(True)
    End Sub

    Private Function GetSelectedAllowedExtensions() As HashSet(Of String)
        Dim allowedExts As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        If chkPdf.Checked Then allowedExts.Add(".pdf")
        If chkEpub.Checked Then allowedExts.Add(".epub")
        If chkMobi.Checked Then allowedExts.Add(".mobi")
        If chkAzw3.Checked Then allowedExts.Add(".azw3")
        If chkDjvu.Checked Then allowedExts.Add(".djvu")
        Return allowedExts
    End Function

    Private Function GetConfiguredRootsList() As List(Of String)
        Dim roots As New List(Of String)()
        If chkScanAllDrives.Checked Then
            For Each drv As DriveInfo In DriveInfo.GetDrives()
                If drv.IsReady AndAlso (drv.DriveType = DriveType.Fixed OrElse drv.DriveType = DriveType.Removable) Then
                    roots.Add(drv.RootDirectory.FullName)
                End If
            Next
        Else
            For Each item In lstFolders.Items
                Dim s As String = item.ToString().Trim()
                If Not String.IsNullOrEmpty(s) Then roots.Add(s)
            Next
        End If
        Return roots
    End Function

    Private Function GetExcludeKeywordsList() As List(Of String)
        Dim excludeWords As New List(Of String)()
        For Each w In txtExcludeKeywords.Text.Split(","c)
            If Not String.IsNullOrEmpty(w.Trim()) Then excludeWords.Add(w.Trim().ToLower())
        Next
        Return excludeWords
    End Function

    Private Sub UpdateResumeButtonState()
        Dim pendingTotal As Integer = _pendingDirs.Count + _pendingFiles.Count
        If pendingTotal > 0 Then
            btnResumeScan.Enabled = True
            btnResumeScan.Text = String.Format("▶ Resume ({0})", pendingTotal)
        Else
            btnResumeScan.Enabled = False
            btnResumeScan.Text = "▶ Resume Scan"
        End If
    End Sub

    Private Sub PersistAutoCheckpoint(offlineRoots As List(Of String))
        Try
            Dim offlineStr As String = If(offlineRoots IsNot Nothing AndAlso offlineRoots.Count > 0, String.Join("|", offlineRoots.ToArray()), "")
            SaveSessionToXml(
                GetAutoCheckpointPath(),
                "[⚡ Last Auto-Checkpoint]",
                _currentSessionStatus,
                GetConfiguredRootsList(),
                chkScanAllDrives.Checked,
                GetSelectedAllowedExtensions(),
                CLng(numMinSizeKb.Value),
                txtExcludeKeywords.Text,
                cmbTargetLibrary.Text.Trim(),
                dtPreview,
                _pendingDirs,
                _pendingFiles,
                _completedDirs,
                offlineStr)
            RefreshSavedSearchesDropdown()
        Catch
        End Try
    End Sub

    Private Sub ExecuteScanWorkflow(isResume As Boolean)
        Dim allowedExts = GetSelectedAllowedExtensions()
        If allowedExts.Count = 0 Then
            MessageBox.Show("Please check at least one eBook format (.pdf, .epub, etc.) to scan.", "Format Required", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return
        End If

        Dim roots = GetConfiguredRootsList()
        If Not isResume AndAlso roots.Count = 0 Then
            MessageBox.Show("Please add at least one folder to scan or check 'Scan all local drives'.", "No Folders Selected", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return
        End If

        Dim minBytes As Long = CLng(numMinSizeKb.Value) * 1024L
        Dim excludeWords = GetExcludeKeywordsList()

        _isScanning = True
        _pauseRequested = False
        _currentSessionStatus = "Scanning"
        Me.Cursor = Cursors.WaitCursor
        btnStartScan.Text = "⏸ Pause Scan"
        btnStartScan.BackColor = Color.FromArgb(217, 119, 6)
        btnResumeScan.Enabled = False
        btnVerifyExistingLinks.Enabled = False
        btnAiEnrichSelected.Enabled = False

        If Not isResume Then
            dtPreview.Rows.Clear()
            _pendingDirs.Clear()
            _pendingFiles.Clear()
            _completedDirs.Clear()
        End If

        pbScan.Style = ProgressBarStyle.Marquee
        lblScanSummary.Text = If(isResume, "Resuming scan from saved checkpoint...", "Scanning directories for eBooks...")
        Application.DoEvents()

        Dim byPath As Dictionary(Of String, Integer) = Nothing
        Dim byHash As Dictionary(Of String, Integer) = Nothing
        LoadExistingLibraryIndex(byPath, byHash)

        Dim offlineRootsOut As New List(Of String)()

        RunResumableDirectoryAndFileScan(
            roots, allowedExts, minBytes, excludeWords, dtPreview,
            _pendingDirs, _pendingFiles, _completedDirs, offlineRootsOut,
            byPath, byHash, isResume, _pauseRequested,
            Sub(phaseText As String, curVal As Integer, maxVal As Integer)
                If maxVal > 0 Then
                    pbScan.Style = ProgressBarStyle.Continuous
                    pbScan.Minimum = 0
                    pbScan.Maximum = maxVal
                    pbScan.Value = Math.Min(curVal, maxVal)
                Else
                    pbScan.Style = ProgressBarStyle.Marquee
                End If
                lblScanSummary.Text = phaseText
                Application.DoEvents()
            End Sub,
            Sub()
                _currentSessionStatus = If(offlineRootsOut.Count > 0, "Offline Stopped", If(_pauseRequested, "Paused", "Scanning"))
                PersistAutoCheckpoint(offlineRootsOut)
            End Sub)

        pbScan.Style = ProgressBarStyle.Continuous
        pbScan.Minimum = 0
        pbScan.Maximum = Math.Max(1, dtPreview.Rows.Count)
        pbScan.Value = pbScan.Maximum

        If offlineRootsOut.Count > 0 Then
            _currentSessionStatus = "Offline Stopped"
        ElseIf _pauseRequested Then
            _currentSessionStatus = "Paused"
        ElseIf _pendingDirs.Count > 0 OrElse _pendingFiles.Count > 0 Then
            _currentSessionStatus = "Paused"
        Else
            _currentSessionStatus = "Completed"
        End If

        PersistAutoCheckpoint(offlineRootsOut)

        _isScanning = False
        _pauseRequested = False
        btnStartScan.Enabled = True
        btnStartScan.Text = "🚀 Scan PC"
        btnStartScan.BackColor = Color.FromArgb(37, 99, 235)
        btnVerifyExistingLinks.Enabled = True
        btnAiEnrichSelected.Enabled = True
        Me.Cursor = Cursors.Default
        UpdateResumeButtonState()

        Dim pendingTotal As Integer = _pendingDirs.Count + _pendingFiles.Count
        If offlineRootsOut.Count > 0 Then
            lblScanSummary.Text = String.Format("⚠️ Offline at {0} — {1} eBooks kept, {2} queued. Reconnect & click '▶ Resume'.",
                                                offlineRootsOut(0), dtPreview.Rows.Count, pendingTotal)
            MessageBox.Show(String.Format(
                "One or more scan locations went offline before finishing:" & vbCrLf &
                "• Offline location(s): {0}" & vbCrLf &
                "• eBooks kept in preview: {1}" & vbCrLf &
                "• Remaining queued folders/files: {2}" & vbCrLf & vbCrLf &
                "Checkpoint auto-saved! Reconnect the drive/folder and click '▶ Resume' to continue from the exact point of stop.",
                String.Join(", ", offlineRootsOut.ToArray()), dtPreview.Rows.Count, pendingTotal),
                "Scan Stopped — Location Offline", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        ElseIf _currentSessionStatus = "Paused" Then
            lblScanSummary.Text = String.Format("⏸ Scan Paused: {0} eBooks kept, {1} queued. Click '▶ Resume' to continue.", dtPreview.Rows.Count, pendingTotal)
        Else
            lblScanSummary.Text = String.Format("Scan Complete: {0} eBooks found ({1} Folders scanned).", dtPreview.Rows.Count, _completedDirs.Count)
        End If
    End Sub

    Private Sub RefreshSavedSearchesDropdown()
        If cmbSavedSearches Is Nothing Then Return
        Dim prevSelected As String = If(cmbSavedSearches.SelectedItem IsNot Nothing, cmbSavedSearches.SelectedItem.ToString(), "")
        cmbSavedSearches.Items.Clear()
        Try
            Dim dirPath As String = GetSavedSearchesDir()
            Dim autoPath As String = GetAutoCheckpointPath()
            If File.Exists(autoPath) Then
                cmbSavedSearches.Items.Add("[⚡ Last Auto-Checkpoint]")
            End If
            Dim files As String() = Directory.GetFiles(dirPath, "*.search.xml")
            Array.Sort(files, StringComparer.OrdinalIgnoreCase)
            For Each f In files
                Dim nameOnly As String = Path.GetFileName(f)
                nameOnly = nameOnly.Substring(0, nameOnly.Length - ".search.xml".Length)
                cmbSavedSearches.Items.Add(nameOnly)
            Next
            If Not String.IsNullOrEmpty(prevSelected) AndAlso cmbSavedSearches.Items.Contains(prevSelected) Then
                cmbSavedSearches.SelectedItem = prevSelected
            ElseIf cmbSavedSearches.Items.Count > 0 Then
                cmbSavedSearches.SelectedIndex = 0
            End If
        Catch
        End Try
    End Sub

    Private Sub TryAutoLoadCheckpointIndicator()
        Try
            Dim autoPath As String = GetAutoCheckpointPath()
            If Not File.Exists(autoPath) Then
                UpdateResumeButtonState()
                Return
            End If
            Dim pDirs As New List(Of KeyValuePair(Of String, String))()
            Dim pFiles As New List(Of KeyValuePair(Of String, String))()
            Dim cDirs As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            Dim meta = LoadSessionFromXml(autoPath, dtPreview, pDirs, pFiles, cDirs)
            If pDirs.Count > 0 OrElse pFiles.Count > 0 Then
                ApplyLoadedSessionToUi(meta, pDirs, pFiles, cDirs)
                lblScanSummary.Text = String.Format("⚡ Unfinished scan restored ({0} eBooks, {1} queued) — click '▶ Resume' when offline locations are ready.",
                                                    dtPreview.Rows.Count, pDirs.Count + pFiles.Count)
            Else
                dtPreview.Rows.Clear()
                UpdateResumeButtonState()
            End If
        Catch
            UpdateResumeButtonState()
        End Try
    End Sub

    Private Sub ApplyLoadedSessionToUi(meta As Dictionary(Of String, String),
                                       pDirs As List(Of KeyValuePair(Of String, String)),
                                       pFiles As List(Of KeyValuePair(Of String, String)),
                                       cDirs As HashSet(Of String))
        _pendingDirs = pDirs
        _pendingFiles = pFiles
        _completedDirs = cDirs
        _currentSessionStatus = If(meta.ContainsKey("SessionStatus"), meta("SessionStatus"), "Loaded")

        If meta.ContainsKey("RootsPipe") Then
            lstFolders.Items.Clear()
            For Each r In meta("RootsPipe").Split("|"c)
                If Not String.IsNullOrEmpty(r.Trim()) Then lstFolders.Items.Add(r.Trim())
            Next
        End If
        If meta.ContainsKey("ScanAllDrives") Then
            chkScanAllDrives.Checked = meta("ScanAllDrives").Equals("True", StringComparison.OrdinalIgnoreCase)
        End If
        If meta.ContainsKey("FormatsPipe") Then
            Dim fmts As New HashSet(Of String)(meta("FormatsPipe").Split("|"c), StringComparer.OrdinalIgnoreCase)
            chkPdf.Checked = fmts.Contains(".pdf")
            chkEpub.Checked = fmts.Contains(".epub")
            chkMobi.Checked = fmts.Contains(".mobi")
            chkAzw3.Checked = fmts.Contains(".azw3")
            chkDjvu.Checked = fmts.Contains(".djvu")
        End If
        If meta.ContainsKey("MinSizeKb") Then
            Dim mVal As Decimal = 150
            If Decimal.TryParse(meta("MinSizeKb"), mVal) Then
                numMinSizeKb.Value = Math.Max(numMinSizeKb.Minimum, Math.Min(numMinSizeKb.Maximum, mVal))
            End If
        End If
        If meta.ContainsKey("ExcludeKeywords") Then txtExcludeKeywords.Text = meta("ExcludeKeywords")
        If meta.ContainsKey("TargetLibrary") AndAlso Not String.IsNullOrEmpty(meta("TargetLibrary")) Then
            cmbTargetLibrary.Text = meta("TargetLibrary")
        End If
        UpdateResumeButtonState()
    End Sub

    Private Sub btnSaveSearch_Click(sender As Object, e As EventArgs)
        Dim defaultName As String = String.Format("Search_{0}", DateTime.Now.ToString("yyyyMMdd_HHmm"))
        Dim searchName As String = Interaction.InputBox("Enter a name for this Saved Search (including current results & any pending offline resume queue):", "Save eBook Search", defaultName)
        If String.IsNullOrEmpty(searchName) OrElse String.IsNullOrEmpty(searchName.Trim()) Then Return

        Dim cleanName As String = searchName.Trim()
        For Each badCh As Char In Path.GetInvalidFileNameChars()
            cleanName = cleanName.Replace(badCh, "_"c)
        Next
        If String.IsNullOrEmpty(cleanName) Then Return

        Try
            dgvPreview.EndEdit()
            Dim outPath As String = Path.Combine(GetSavedSearchesDir(), cleanName & ".search.xml")
            SaveSessionToXml(
                outPath,
                cleanName,
                _currentSessionStatus,
                GetConfiguredRootsList(),
                chkScanAllDrives.Checked,
                GetSelectedAllowedExtensions(),
                CLng(numMinSizeKb.Value),
                txtExcludeKeywords.Text,
                cmbTargetLibrary.Text.Trim(),
                dtPreview,
                _pendingDirs,
                _pendingFiles,
                _completedDirs,
                "")
            RefreshSavedSearchesDropdown()
            If cmbSavedSearches.Items.Contains(cleanName) Then cmbSavedSearches.SelectedItem = cleanName
            lblScanSummary.Text = String.Format("💾 Saved search '{0}' ({1} eBooks, {2} pending resume).", cleanName, dtPreview.Rows.Count, _pendingDirs.Count + _pendingFiles.Count)
        Catch ex As Exception
            MessageBox.Show("Failed to save search: " & ex.Message, "Save Error", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    Private Sub btnLoadSearch_Click(sender As Object, e As EventArgs)
        If cmbSavedSearches.SelectedItem Is Nothing Then
            MessageBox.Show("Please select a saved search or checkpoint from the dropdown first.", "No Selection", MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return
        End If

        Dim sel As String = cmbSavedSearches.SelectedItem.ToString()
        Dim targetFile As String = If(sel = "[⚡ Last Auto-Checkpoint]", GetAutoCheckpointPath(), Path.Combine(GetSavedSearchesDir(), sel & ".search.xml"))
        If Not File.Exists(targetFile) Then
            MessageBox.Show("Saved search file no longer exists on disk.", "File Missing", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            RefreshSavedSearchesDropdown()
            Return
        End If

        Try
            Dim pDirs As New List(Of KeyValuePair(Of String, String))()
            Dim pFiles As New List(Of KeyValuePair(Of String, String))()
            Dim cDirs As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            Dim meta = LoadSessionFromXml(targetFile, dtPreview, pDirs, pFiles, cDirs)
            ApplyLoadedSessionToUi(meta, pDirs, pFiles, cDirs)
            Dim pendingTotal As Integer = _pendingDirs.Count + _pendingFiles.Count
            lblScanSummary.Text = String.Format("📂 Loaded '{0}': {1} eBooks ({2} queued for Resume).", sel, dtPreview.Rows.Count, pendingTotal)
        Catch ex As Exception
            MessageBox.Show("Failed to load saved search: " & ex.Message, "Load Error", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    Private Sub btnDeleteSearch_Click(sender As Object, e As EventArgs)
        If cmbSavedSearches.SelectedItem Is Nothing Then Return
        Dim sel As String = cmbSavedSearches.SelectedItem.ToString()
        Dim targetFile As String = If(sel = "[⚡ Last Auto-Checkpoint]", GetAutoCheckpointPath(), Path.Combine(GetSavedSearchesDir(), sel & ".search.xml"))
        If MessageBox.Show(String.Format("Delete saved search '{0}'?", sel), "Confirm Delete", MessageBoxButtons.YesNo, MessageBoxIcon.Question) <> DialogResult.Yes Then
            Return
        End If
        Try
            If File.Exists(targetFile) Then File.Delete(targetFile)
            RefreshSavedSearchesDropdown()
            lblScanSummary.Text = String.Format("🗑 Deleted '{0}'.", sel)
        Catch ex As Exception
            MessageBox.Show("Could not delete saved search: " & ex.Message, "Delete Error", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    Public Shared Function GetSavedSearchesDir() As String
        Dim dirPath As String = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SavedSearches")
        If Not Directory.Exists(dirPath) Then Directory.CreateDirectory(dirPath)
        Return dirPath
    End Function

    Public Shared Function GetAutoCheckpointPath() As String
        Return Path.Combine(GetSavedSearchesDir(), "_AutoCheckpoint.xml")
    End Function

    Public Shared Function IsLocationOnline(pathOrRoot As String) As Boolean
        Try
            If String.IsNullOrEmpty(pathOrRoot) Then Return False
            Dim p As String = pathOrRoot.Trim()
            If Not p.StartsWith("\\") Then
                Dim root As String = Path.GetPathRoot(p)
                If Not String.IsNullOrEmpty(root) AndAlso root.Length >= 2 AndAlso root(1) = ":"c Then
                    Dim drv As New DriveInfo(root)
                    If Not drv.IsReady Then Return False
                End If
            End If
            Return Directory.Exists(p)
        Catch
            Return False
        End Try
    End Function

    Public Shared Sub SaveSessionToXml(xmlPath As String,
                                        searchName As String,
                                        sessionStatus As String,
                                        roots As List(Of String),
                                        scanAllDrives As Boolean,
                                        allowedExts As HashSet(Of String),
                                        minSizeKb As Long,
                                        excludeKeywords As String,
                                        targetLibrary As String,
                                        dtSource As DataTable,
                                        pendingDirs As List(Of KeyValuePair(Of String, String)),
                                        pendingFiles As List(Of KeyValuePair(Of String, String)),
                                        completedDirs As HashSet(Of String),
                                        offlineLocations As String)
        Dim parentDir As String = Path.GetDirectoryName(xmlPath)
        If Not String.IsNullOrEmpty(parentDir) AndAlso Not Directory.Exists(parentDir) Then
            Directory.CreateDirectory(parentDir)
        End If

        Dim ds As New DataSet("EbookSearchSession")

        Dim dtMeta As New DataTable("Meta")
        dtMeta.Columns.Add("SearchName", GetType(String))
        dtMeta.Columns.Add("SavedAt", GetType(String))
        dtMeta.Columns.Add("SessionStatus", GetType(String))
        dtMeta.Columns.Add("RootsPipe", GetType(String))
        dtMeta.Columns.Add("ScanAllDrives", GetType(String))
        dtMeta.Columns.Add("FormatsPipe", GetType(String))
        dtMeta.Columns.Add("MinSizeKb", GetType(String))
        dtMeta.Columns.Add("ExcludeKeywords", GetType(String))
        dtMeta.Columns.Add("TargetLibrary", GetType(String))
        dtMeta.Columns.Add("OfflineLocations", GetType(String))

        Dim extArr(allowedExts.Count - 1) As String
        allowedExts.CopyTo(extArr)
        dtMeta.Rows.Add(
            searchName,
            DateTime.Now.ToString("o"),
            sessionStatus,
            If(roots IsNot Nothing, String.Join("|", roots.ToArray()), ""),
            If(scanAllDrives, "True", "False"),
            String.Join("|", extArr),
            minSizeKb.ToString(),
            excludeKeywords,
            targetLibrary,
            offlineLocations)
        ds.Tables.Add(dtMeta)

        Dim dtPrevCopy As DataTable = dtSource.Copy()
        dtPrevCopy.TableName = "Preview"
        ds.Tables.Add(dtPrevCopy)

        Dim dtPendingDirs As New DataTable("PendingDirs")
        dtPendingDirs.Columns.Add("ScanRoot", GetType(String))
        dtPendingDirs.Columns.Add("DirPath", GetType(String))
        For Each kv In pendingDirs
            dtPendingDirs.Rows.Add(kv.Key, kv.Value)
        Next
        ds.Tables.Add(dtPendingDirs)

        Dim dtPendingFiles As New DataTable("PendingFiles")
        dtPendingFiles.Columns.Add("ScanRoot", GetType(String))
        dtPendingFiles.Columns.Add("FilePath", GetType(String))
        For Each kv In pendingFiles
            dtPendingFiles.Rows.Add(kv.Key, kv.Value)
        Next
        ds.Tables.Add(dtPendingFiles)

        Dim dtCompletedDirs As New DataTable("CompletedDirs")
        dtCompletedDirs.Columns.Add("DirPath", GetType(String))
        For Each d In completedDirs
            dtCompletedDirs.Rows.Add(d)
        Next
        ds.Tables.Add(dtCompletedDirs)

        Dim tmpPath As String = xmlPath & ".tmp"
        ds.WriteXml(tmpPath, XmlWriteMode.WriteSchema)
        File.Copy(tmpPath, xmlPath, True)
        If File.Exists(tmpPath) Then File.Delete(tmpPath)
    End Sub

    Public Shared Function LoadSessionFromXml(xmlPath As String,
                                              dtTarget As DataTable,
                                              pendingDirsOut As List(Of KeyValuePair(Of String, String)),
                                              pendingFilesOut As List(Of KeyValuePair(Of String, String)),
                                              completedDirsOut As HashSet(Of String)) As Dictionary(Of String, String)
        Dim meta As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        Dim ds As New DataSet()
        ds.ReadXml(xmlPath, XmlReadMode.ReadSchema)

        If ds.Tables.Contains("Meta") AndAlso ds.Tables("Meta").Rows.Count > 0 Then
            Dim mRow As DataRow = ds.Tables("Meta").Rows(0)
            For Each col As DataColumn In ds.Tables("Meta").Columns
                meta(col.ColumnName) = If(mRow.IsNull(col), "", mRow(col).ToString())
            Next
        End If

        dtTarget.Rows.Clear()
        If ds.Tables.Contains("Preview") Then
            Dim srcPrev As DataTable = ds.Tables("Preview")
            For Each sRow As DataRow In srcPrev.Rows
                Dim nRow As DataRow = dtTarget.NewRow()
                For Each col As DataColumn In dtTarget.Columns
                    If srcPrev.Columns.Contains(col.ColumnName) AndAlso Not sRow.IsNull(col.ColumnName) Then
                        If col.DataType Is GetType(Double) Then
                            nRow(col.ColumnName) = Convert.ToDouble(sRow(col.ColumnName))
                        ElseIf col.DataType Is GetType(Long) Then
                            nRow(col.ColumnName) = Convert.ToInt64(sRow(col.ColumnName))
                        ElseIf col.DataType Is GetType(Integer) Then
                            nRow(col.ColumnName) = Convert.ToInt32(sRow(col.ColumnName))
                        ElseIf col.DataType Is GetType(Boolean) Then
                            nRow(col.ColumnName) = Convert.ToBoolean(sRow(col.ColumnName))
                        Else
                            nRow(col.ColumnName) = sRow(col.ColumnName).ToString()
                        End If
                    End If
                Next
                dtTarget.Rows.Add(nRow)
            Next
        End If

        pendingDirsOut.Clear()
        If ds.Tables.Contains("PendingDirs") Then
            For Each r As DataRow In ds.Tables("PendingDirs").Rows
                pendingDirsOut.Add(New KeyValuePair(Of String, String)(r("ScanRoot").ToString(), r("DirPath").ToString()))
            Next
        End If

        pendingFilesOut.Clear()
        If ds.Tables.Contains("PendingFiles") Then
            For Each r As DataRow In ds.Tables("PendingFiles").Rows
                pendingFilesOut.Add(New KeyValuePair(Of String, String)(r("ScanRoot").ToString(), r("FilePath").ToString()))
            Next
        End If

        completedDirsOut.Clear()
        If ds.Tables.Contains("CompletedDirs") Then
            For Each r As DataRow In ds.Tables("CompletedDirs").Rows
                completedDirsOut.Add(r("DirPath").ToString())
            Next
        End If

        Return meta
    End Function

    Public Shared Sub RunResumableDirectoryAndFileScan(
        roots As List(Of String),
        allowedExts As HashSet(Of String),
        minBytes As Long,
        excludeWords As List(Of String),
        dtTarget As DataTable,
        pendingDirs As List(Of KeyValuePair(Of String, String)),
        pendingFiles As List(Of KeyValuePair(Of String, String)),
        completedDirs As HashSet(Of String),
        offlineRootsOut As List(Of String),
        byPath As Dictionary(Of String, Integer),
        byHash As Dictionary(Of String, Integer),
        isResume As Boolean,
        ByRef pauseRequested As Boolean,
        progressCallback As Action(Of String, Integer, Integer),
        autoCheckpointCallback As Action)

        Dim skipDirs As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
            "windows", "program files", "program files (x86)", "programdata", "$recycle.bin",
            "system volume information", "appdata", "node_modules", ".git", ".vs", "obj", "bin", "recovery"
        }

        Dim seenFiles As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each existingRow As DataRow In dtTarget.Rows
            If Not existingRow.IsNull("FilePath") Then
                Dim efp As String = existingRow("FilePath").ToString().Trim()
                If Not String.IsNullOrEmpty(efp) Then seenFiles.Add(efp)
            End If
        Next
        For Each kv In pendingFiles
            If Not String.IsNullOrEmpty(kv.Value) Then seenFiles.Add(kv.Value)
        Next

        Dim offlineRootsSet As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim recordOfflineRoot = Sub(rt As String)
                                    If Not String.IsNullOrEmpty(rt) AndAlso Not offlineRootsSet.Contains(rt) Then
                                        offlineRootsSet.Add(rt)
                                        offlineRootsOut.Add(rt)
                                    End If
                                End Sub

        Dim workStack As New Stack(Of KeyValuePair(Of String, String))()
        Dim deferredDirs As New List(Of KeyValuePair(Of String, String))()

        If Not isResume Then
            For Each rt In roots
                If IsLocationOnline(rt) Then
                    workStack.Push(New KeyValuePair(Of String, String)(rt, rt))
                Else
                    recordOfflineRoot(rt)
                    deferredDirs.Add(New KeyValuePair(Of String, String)(rt, rt))
                End If
            Next
        Else
            ' Push in reverse so stack pops original order
            For idx As Integer = pendingDirs.Count - 1 To 0 Step -1
                Dim kv = pendingDirs(idx)
                If IsLocationOnline(kv.Key) Then
                    workStack.Push(kv)
                Else
                    recordOfflineRoot(kv.Key)
                    deferredDirs.Add(kv)
                End If
            Next
            pendingDirs.Clear()
        End If

        Dim filesToAnalyze As New List(Of KeyValuePair(Of String, String))()
        Dim dirCounter As Integer = 0

        ' Phase A: Offline-aware & pausable directory traversal
        While workStack.Count > 0
            If pauseRequested Then
                While workStack.Count > 0
                    deferredDirs.Add(workStack.Pop())
                End While
                Exit While
            End If

            Dim item = workStack.Pop()
            Dim scanRoot As String = item.Key
            Dim currentDir As String = item.Value

            If completedDirs.Contains(currentDir) Then Continue While
            If offlineRootsSet.Contains(scanRoot) OrElse Not IsLocationOnline(scanRoot) Then
                recordOfflineRoot(scanRoot)
                deferredDirs.Add(item)
                Continue While
            End If

            dirCounter += 1
            If dirCounter Mod 30 = 0 Then
                If progressCallback IsNot Nothing Then
                    progressCallback.Invoke(String.Format("Scanning folders ({0} scanned, {1} queued)...", completedDirs.Count, workStack.Count + deferredDirs.Count), 0, 0)
                End If
                If autoCheckpointCallback IsNot Nothing Then
                    pendingDirs.Clear()
                    pendingDirs.AddRange(deferredDirs)
                    pendingDirs.AddRange(workStack.ToArray())
                    autoCheckpointCallback.Invoke()
                End If
            End If

            Try
                Dim dirFiles As String() = Directory.GetFiles(currentDir)
                For Each f In dirFiles
                    If seenFiles.Contains(f) Then Continue For
                    Dim ext As String = Path.GetExtension(f)
                    If String.IsNullOrEmpty(ext) OrElse Not allowedExts.Contains(ext) Then Continue For

                    Dim fNameLower As String = Path.GetFileNameWithoutExtension(f).ToLower()
                    Dim excluded As Boolean = False
                    For Each kw In excludeWords
                        If fNameLower.Contains(kw) Then
                            excluded = True
                            Exit For
                        End If
                    Next
                    If excluded Then Continue For

                    Dim fi As New FileInfo(f)
                    If fi.Length < minBytes Then Continue For

                    seenFiles.Add(f)
                    filesToAnalyze.Add(New KeyValuePair(Of String, String)(scanRoot, f))
                Next

                Dim subDirs As String() = Directory.GetDirectories(currentDir)
                For Each subDir In subDirs
                    Dim dName As String = Path.GetFileName(subDir)
                    If String.IsNullOrEmpty(dName) OrElse dName.StartsWith(".") OrElse dName.StartsWith("$") Then Continue For
                    If skipDirs.Contains(dName) Then Continue For
                    workStack.Push(New KeyValuePair(Of String, String)(scanRoot, subDir))
                Next

                completedDirs.Add(currentDir)
            Catch uae As UnauthorizedAccessException
                ' Normal protected system directory - do not treat as offline
            Catch ioEx As Exception
                If Not IsLocationOnline(scanRoot) OrElse TypeOf ioEx Is IOException OrElse TypeOf ioEx Is DirectoryNotFoundException Then
                    deferredDirs.Add(item)
                    If Not IsLocationOnline(scanRoot) Then recordOfflineRoot(scanRoot)
                End If
            End Try
        End While

        ' Phase B: Offline-aware & pausable file metadata + SHA-256 analysis
        Dim activeFiles As New List(Of KeyValuePair(Of String, String))()
        Dim deferredFiles As New List(Of KeyValuePair(Of String, String))()

        For Each kv In pendingFiles
            If offlineRootsSet.Contains(kv.Key) OrElse Not IsLocationOnline(kv.Key) Then
                recordOfflineRoot(kv.Key)
                deferredFiles.Add(kv)
            Else
                activeFiles.Add(kv)
            End If
        Next
        pendingFiles.Clear()
        activeFiles.AddRange(filesToAnalyze)

        For i As Integer = 0 To activeFiles.Count - 1
            If pauseRequested Then
                For remIdx As Integer = i To activeFiles.Count - 1
                    deferredFiles.Add(activeFiles(remIdx))
                Next
                Exit For
            End If

            Dim item = activeFiles(i)
            Dim scanRoot As String = item.Key
            Dim fp As String = item.Value

            If offlineRootsSet.Contains(scanRoot) OrElse Not IsLocationOnline(scanRoot) Then
                recordOfflineRoot(scanRoot)
                deferredFiles.Add(item)
                Continue For
            End If

            If i Mod 15 = 0 Then
                If progressCallback IsNot Nothing Then
                    progressCallback.Invoke(String.Format("Analyzing metadata & hash ({0}/{1}): {2}", i + 1, activeFiles.Count, Path.GetFileName(fp)), i + 1, Math.Max(1, activeFiles.Count))
                End If
                If autoCheckpointCallback IsNot Nothing Then
                    pendingDirs.Clear()
                    pendingDirs.AddRange(deferredDirs)
                    pendingFiles.Clear()
                    pendingFiles.AddRange(deferredFiles)
                    For remIdx As Integer = i To activeFiles.Count - 1
                        pendingFiles.Add(activeFiles(remIdx))
                    Next
                    autoCheckpointCallback.Invoke()
                End If
            End If

            Try
                Dim fi As New FileInfo(fp)
                If Not fi.Exists Then
                    If Not IsLocationOnline(scanRoot) Then Throw New IOException("Scan location went offline")
                    Continue For
                End If

                Dim ext As String = fi.Extension.TrimStart("."c).ToUpper()
                Dim fHash As String = Program.ComputeFastFileHash(fp)

                Dim status As String = "New"
                Dim shouldImport As Boolean = True
                Dim existingId As Integer = 0

                If byPath IsNot Nothing AndAlso byPath.ContainsKey(fp) Then
                    status = "Already Linked"
                    shouldImport = False
                    existingId = byPath(fp)
                ElseIf byHash IsNot Nothing AndAlso Not String.IsNullOrEmpty(fHash) AndAlso byHash.ContainsKey(fHash) Then
                    status = "Moved - Auto-Relink"
                    shouldImport = True
                    existingId = byHash(fHash)
                End If

                Dim title As String = ""
                Dim author As String = ""
                Dim category As String = ""
                Dim isbn As String = ""

                ExtractLocalFileMetadata(fp, title, author, category, isbn)

                Dim row As DataRow = dtTarget.NewRow()
                row("Import") = shouldImport
                row("Status") = status
                row("Format") = ext
                row("Title") = title
                row("Author") = author
                row("Category") = category
                row("ISBN") = isbn
                row("Size") = CDbl(fi.Length) / 1048576.0R
                row("FilePath") = fp
                row("FileHash") = fHash
                row("FileSizeBytes") = fi.Length
                row("ExistingBookID") = existingId
                dtTarget.Rows.Add(row)
            Catch ex As Exception
                If Not IsLocationOnline(scanRoot) OrElse TypeOf ex Is IOException Then
                    deferredFiles.Add(item)
                    If Not IsLocationOnline(scanRoot) Then recordOfflineRoot(scanRoot)
                End If
            End Try
        Next

        pendingDirs.Clear()
        pendingDirs.AddRange(deferredDirs)
        pendingFiles.Clear()
        pendingFiles.AddRange(deferredFiles)
    End Sub

    ' Safe recursive directory walker that skips Windows, Program Files, AppData, recycle bins, and permission blocks
    Private Sub CollectEbookFilesSafe(dirPath As String, allowedExts As HashSet(Of String), minBytes As Long, excludeWords As List(Of String), results As List(Of String), seenFiles As HashSet(Of String))
        Dim stack As New Stack(Of String)()
        stack.Push(dirPath)

        Dim skipDirs As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
            "windows", "program files", "program files (x86)", "programdata", "$recycle.bin",
            "system volume information", "appdata", "node_modules", ".git", ".vs", "obj", "bin", "recovery"
        }

        While stack.Count > 0
            Dim currentDir As String = stack.Pop()
            If stack.Count Mod 25 = 0 Then Application.DoEvents()

            Try
                For Each f In Directory.GetFiles(currentDir)
                    If seenFiles.Contains(f) Then Continue For
                    Dim ext As String = Path.GetExtension(f)
                    If String.IsNullOrEmpty(ext) OrElse Not allowedExts.Contains(ext) Then Continue For

                    Dim fNameLower As String = Path.GetFileNameWithoutExtension(f).ToLower()
                    Dim excluded As Boolean = False
                    For Each kw In excludeWords
                        If fNameLower.Contains(kw) Then
                            excluded = True
                            Exit For
                        End If
                    Next
                    If excluded Then Continue For

                    Dim fi As New FileInfo(f)
                    If fi.Length < minBytes Then Continue For

                    seenFiles.Add(f)
                    results.Add(f)
                Next
            Catch
            End Try

            Try
                For Each subDir In Directory.GetDirectories(currentDir)
                    Dim dName As String = Path.GetFileName(subDir)
                    If String.IsNullOrEmpty(dName) OrElse dName.StartsWith(".") OrElse dName.StartsWith("$") Then Continue For
                    If skipDirs.Contains(dName) Then Continue For
                    stack.Push(subDir)
                Next
            Catch
            End Try
        End While
    End Sub

    ' Hybrid Stage 1: Extract Title, Author, ISBN, and Category from filename, parent folder, and PDF/EPUB header bytes
    Public Shared Sub ExtractLocalFileMetadata(filePath As String, ByRef title As String, ByRef author As String, ByRef category As String, ByRef isbn As String)
        Dim rawName As String = Path.GetFileNameWithoutExtension(filePath)
        Dim cleanName As String = rawName.Replace("_", " ").Replace(".", " ").Trim()

        ' Extract ISBN if present in filename
        Dim isbnMatch = Regex.Match(rawName, "(97[89][-\s]?\d{1,5}[-\s]?\d{1,7}[-\s]?\d{1,6}[-\s]?\d|\b\d{9}[\dXx]\b)")
        If isbnMatch.Success Then
            isbn = isbnMatch.Value.Replace("-", "").Replace(" ", "").Trim()
            cleanName = cleanName.Replace(isbnMatch.Value, "").Trim(" "c, "-"c, "("c, ")"c, "["c, "]"c)
        End If

        ' Check "Author - Title" or "Title - Author" pattern in filename
        If cleanName.Contains(" - ") Then
            Dim parts As String() = cleanName.Split(New String() {" - "}, StringSplitOptions.RemoveEmptyEntries)
            If parts.Length >= 2 Then
                author = parts(0).Trim()
                title = parts(1).Trim()
            Else
                title = cleanName
            End If
        ElseIf cleanName.ToLower().Contains(" by ") Then
            Dim idx As Integer = cleanName.ToLower().LastIndexOf(" by ")
            title = cleanName.Substring(0, idx).Trim()
            author = cleanName.Substring(idx + 4).Trim()
        Else
            title = cleanName
        End If

        ' Try lightweight PDF header inspection (/Title and /Author or ISBN inside first 32KB)
        Dim ext As String = Path.GetExtension(filePath).ToLower()
        If ext = ".pdf" Then
            Try
                Using fs As New FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
                    Dim bufLen As Integer = CInt(Math.Min(32768, fs.Length))
                    Dim buf(bufLen - 1) As Byte
                    fs.Read(buf, 0, bufLen)
                    Dim headerText As String = Encoding.ASCII.GetString(buf)

                    Dim mTitle = Regex.Match(headerText, "/Title\s*\(([^\)]{3,120})\)")
                    If mTitle.Success Then
                        Dim candidateTitle As String = mTitle.Groups(1).Value.Trim()
                        If Not candidateTitle.ToLower().Contains("microsoft word") AndAlso Not candidateTitle.ToLower().Contains("untitled") AndAlso candidateTitle.Length > 3 Then
                            If String.IsNullOrEmpty(title) OrElse title.Length < 4 Then title = candidateTitle
                        End If
                    End If

                    Dim mAuthor = Regex.Match(headerText, "/Author\s*\(([^\)]{2,80})\)")
                    If mAuthor.Success AndAlso String.IsNullOrEmpty(author) Then
                        Dim candidateAuthor As String = mAuthor.Groups(1).Value.Trim()
                        If Not candidateAuthor.ToLower().Contains("admin") AndAlso Not candidateAuthor.ToLower().Contains("user") Then
                            author = candidateAuthor
                        End If
                    End If

                    If String.IsNullOrEmpty(isbn) Then
                        Dim mIsbn = Regex.Match(headerText, "ISBN(?:-13|-10)?[\s:]*([0-9\-]{10,17})", RegexOptions.IgnoreCase)
                        If mIsbn.Success Then
                            Dim candIsbn = mIsbn.Groups(1).Value.Replace("-", "").Trim()
                            If candIsbn.Length = 10 OrElse candIsbn.Length = 13 Then isbn = candIsbn
                        End If
                    End If
                End Using
            Catch
            End Try
        ElseIf ext = ".epub" Then
            Try
                Using archive As ZipArchive = ZipFile.OpenRead(filePath)
                    Dim opfEntry As ZipArchiveEntry = Nothing
                    For Each entry As ZipArchiveEntry In archive.Entries
                        If entry.FullName.EndsWith(".opf", StringComparison.OrdinalIgnoreCase) Then
                            opfEntry = entry
                            Exit For
                        End If
                    Next
                    If opfEntry IsNot Nothing Then
                        Using srOpf As New StreamReader(opfEntry.Open(), Encoding.UTF8)
                            Dim opfText As String = srOpf.ReadToEnd()
                            Dim mT = Regex.Match(opfText, "<dc:title[^>]*>([^<]+)</dc:title>", RegexOptions.IgnoreCase)
                            If mT.Success Then
                                Dim candT As String = WebUtility.HtmlDecode(mT.Groups(1).Value.Trim())
                                If candT.Length > 2 Then title = candT
                            End If
                            Dim mA = Regex.Match(opfText, "<dc:creator[^>]*>([^<]+)</dc:creator>", RegexOptions.IgnoreCase)
                            If mA.Success Then
                                Dim candA As String = WebUtility.HtmlDecode(mA.Groups(1).Value.Trim())
                                If Not String.IsNullOrEmpty(candA) Then author = candA
                            End If
                            Dim mS = Regex.Match(opfText, "<dc:subject[^>]*>([^<]+)</dc:subject>", RegexOptions.IgnoreCase)
                            If mS.Success Then
                                Dim candS As String = WebUtility.HtmlDecode(mS.Groups(1).Value.Trim())
                                If Not String.IsNullOrEmpty(candS) Then category = candS
                            End If
                            If String.IsNullOrEmpty(isbn) Then
                                Dim mI = Regex.Match(opfText, "<dc:identifier[^>]*>[^<]*?(97[89][-\s]?\d{1,5}[-\s]?\d{1,7}[-\s]?\d{1,6}[-\s]?\d|\b\d{9}[\dXx]\b)[^<]*?</dc:identifier>", RegexOptions.IgnoreCase)
                                If mI.Success Then
                                    isbn = mI.Groups(1).Value.Replace("-", "").Replace(" ", "").Trim()
                                End If
                            End If
                        End Using
                    End If
                End Using
            Catch
            End Try
        End If

        If String.IsNullOrEmpty(title) Then title = rawName
        If String.IsNullOrEmpty(author) Then author = "Unknown Author"

        ' Infer category from parent folder name and title keywords if not set from EPUB subject
        If String.IsNullOrEmpty(category) Then
            category = InferCategoryFromFolderAndTitle(filePath, title)
        End If
    End Sub

    Public Shared Function InferCategoryFromFolderAndTitle(filePath As String, title As String) As String
        Dim parentDir As String = ""
        Try
            parentDir = Path.GetFileName(Path.GetDirectoryName(filePath))
        Catch
        End Try

        Dim genericFolders As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
            "downloads", "documents", "desktop", "books", "ebooks", "e-books", "pdfs", "pdf", "library", "my k library", "new folder", "users"
        }

        Dim combined As String = (parentDir & " " & title).ToLower()

        If combined.Contains("python") OrElse combined.Contains("java") OrElse combined.Contains("c++") OrElse combined.Contains("c#") OrElse combined.Contains("code") OrElse combined.Contains("programming") OrElse combined.Contains("software") OrElse combined.Contains("algorithm") OrElse combined.Contains("linux") OrElse combined.Contains("sql") OrElse combined.Contains("database") OrElse combined.Contains("web") OrElse combined.Contains("artificial intelligence") OrElse combined.Contains("machine learning") Then
            Return "Computers"
        ElseIf combined.Contains("physics") OrElse combined.Contains("chemistry") OrElse combined.Contains("biology") OrElse combined.Contains("quantum") OrElse combined.Contains("science") OrElse combined.Contains("math") OrElse combined.Contains("calculus") Then
            Return "Science"
        ElseIf combined.Contains("engineering") OrElse combined.Contains("circuit") OrElse combined.Contains("robotics") OrElse combined.Contains("technology") OrElse combined.Contains("network") Then
            Return "Technology"
        ElseIf combined.Contains("history") OrElse combined.Contains("empire") OrElse combined.Contains("war") OrElse combined.Contains("civilization") OrElse combined.Contains("تاريخ") Then
            Return "History"
        ElseIf combined.Contains("philosophy") OrElse combined.Contains("ethics") OrElse combined.Contains("فلسفة") Then
            Return "Philosophy"
        ElseIf combined.Contains("psychology") OrElse combined.Contains("mind") OrElse combined.Contains("habit") OrElse combined.Contains("عقل") OrElse combined.Contains("نفس") Then
            Return "Psychology"
        ElseIf combined.Contains("business") OrElse combined.Contains("management") OrElse combined.Contains("marketing") OrElse combined.Contains("startup") OrElse combined.Contains("leadership") Then
            Return "Business"
        ElseIf combined.Contains("economics") OrElse combined.Contains("finance") OrElse combined.Contains("investing") OrElse combined.Contains("money") Then
            Return "Economics"
        ElseIf combined.Contains("medicine") OrElse combined.Contains("anatomy") OrElse combined.Contains("clinical") OrElse combined.Contains("health") OrElse combined.Contains("طب") Then
            Return "Medicine"
        ElseIf combined.Contains("novel") OrElse combined.Contains("fiction") OrElse combined.Contains("story") OrElse combined.Contains("رواية") OrElse combined.Contains("قصص") Then
            Return "Fiction"
        ElseIf combined.Contains("religion") OrElse combined.Contains("islam") OrElse combined.Contains("quran") OrElse combined.Contains("fiqh") OrElse combined.Contains("دين") OrElse combined.Contains("تفسير") Then
            Return "Religion"
        ElseIf combined.Contains("literature") OrElse combined.Contains("poetry") OrElse combined.Contains("أدب") OrElse combined.Contains("شعر") Then
            Return "Literature"
        ElseIf combined.Contains("law") OrElse combined.Contains("legal") OrElse combined.Contains("قانون") Then
            Return "Law"
        ElseIf combined.Contains("art") OrElse combined.Contains("design") OrElse combined.Contains("architecture") Then
            Return "Art"
        End If

        If Not String.IsNullOrEmpty(parentDir) AndAlso Not genericFolders.Contains(parentDir) AndAlso parentDir.Length >= 3 AndAlso parentDir.Length <= 35 Then
            Return parentDir
        End If

        Return "Reference"
    End Function

    ' Verify & Heal Existing Library Links: scans current database eBooks, flags missing files, and auto-heals moved files via SHA-256 hash
    Private Sub btnVerifyExistingLinks_Click(sender As Object, e As EventArgs)
        Me.Cursor = Cursors.WaitCursor
        dtPreview.Rows.Clear()
        lblScanSummary.Text = "Verifying all linked eBook files in the database..."
        Application.DoEvents()

        ' Build a hash index of files currently in selected folders so we can auto-heal moved files
        Dim hashToCurrentFile As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        Dim allowedExts As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {".pdf", ".epub", ".mobi", ".azw3", ".djvu"}
        Dim roots As New List(Of String)()
        For Each item In lstFolders.Items
            If Directory.Exists(item.ToString()) Then roots.Add(item.ToString())
        Next

        Dim diskFiles As New List(Of String)()
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each r In roots
            CollectEbookFilesSafe(r, allowedExts, 1024, New List(Of String)(), diskFiles, seen)
        Next
        For Each df In diskFiles
            Dim h As String = Program.ComputeFastFileHash(df)
            If Not String.IsNullOrEmpty(h) AndAlso Not hashToCurrentFile.ContainsKey(h) Then
                hashToCurrentFile.Add(h, df)
            End If
        Next

        Dim healthyCount As Integer = 0
        Dim healedCount As Integer = 0
        Dim brokenCount As Integer = 0

        Try
            Using conn As New OleDbConnection(Program.connString)
                conn.Open()
                Dim cmd As New OleDbCommand("SELECT ID, Title, Author, Genre, ISBN, BookFormat, FilePath, FileHash, FileSizeBytes FROM Books WHERE FilePath IS NOT NULL AND FilePath <> ''", conn)
                Using reader = cmd.ExecuteReader()
                    While reader.Read()
                        Dim bid As Integer = Convert.ToInt32(reader("ID"))
                        Dim title As String = reader("Title").ToString()
                        Dim author As String = If(reader("Author") Is DBNull.Value, "", reader("Author").ToString())
                        Dim genre As String = If(reader("Genre") Is DBNull.Value, "Reference", reader("Genre").ToString())
                        Dim isbn As String = If(reader("ISBN") Is DBNull.Value, "", reader("ISBN").ToString())
                        Dim fmt As String = If(reader("BookFormat") Is DBNull.Value, "PDF", reader("BookFormat").ToString())
                        Dim fp As String = reader("FilePath").ToString()
                        Dim fh As String = If(reader("FileHash") Is DBNull.Value, "", reader("FileHash").ToString())
                        Dim fSize As Long = If(reader("FileSizeBytes") Is DBNull.Value, 0L, Convert.ToInt64(reader("FileSizeBytes")))

                        Dim status As String = "Linked"
                        Dim checkImport As Boolean = False

                        If File.Exists(fp) Then
                            status = "Linked (OK)"
                            healthyCount += 1
                            If String.IsNullOrEmpty(fh) Then
                                fh = Program.ComputeFastFileHash(fp)
                                checkImport = True
                            End If
                        ElseIf Not String.IsNullOrEmpty(fh) AndAlso hashToCurrentFile.ContainsKey(fh) Then
                            fp = hashToCurrentFile(fh)
                            status = "Moved - Auto-Relink"
                            checkImport = True
                            healedCount += 1
                        Else
                            status = "Broken Link"
                            checkImport = False
                            brokenCount += 1
                        End If

                        Dim row As DataRow = dtPreview.NewRow()
                        row("Import") = checkImport
                        row("Status") = status
                        row("Format") = fmt
                        row("Title") = title
                        row("Author") = author
                        row("Category") = genre
                        row("ISBN") = isbn
                        row("Size") = CDbl(fSize) / 1048576.0R
                        row("FilePath") = fp
                        row("FileHash") = fh
                        row("FileSizeBytes") = fSize
                        row("ExistingBookID") = bid
                        dtPreview.Rows.Add(row)
                    End While
                End Using
            End Using
        Catch ex As Exception
            MessageBox.Show("Error verifying links: " & ex.Message)
        Finally
            Me.Cursor = Cursors.Default
        End Try

        lblScanSummary.Text = String.Format("Link Verification Complete: {0} Healthy, {1} Moved (Checked for Auto-Relink), {2} Broken Links.", healthyCount, healedCount, brokenCount)
    End Sub

    ' Hybrid Stage 2: Enrich checked rows using Google Books API + Gemini AI for smart categorization & author normalization
    Private Sub btnAiEnrichSelected_Click(sender As Object, e As EventArgs)
        If dtPreview.Rows.Count = 0 Then
            MessageBox.Show("Please run a scan first so there are books in the preview table to enrich.", "No Books to Enrich")
            Return
        End If
        dgvPreview.EndEdit()

        Me.Cursor = Cursors.WaitCursor
        btnAiEnrichSelected.Enabled = False
        Dim enrichedCount As Integer = 0
        Dim checkedRows As New List(Of DataRow)()
        For Each r As DataRow In dtPreview.Rows
            If CBool(r("Import")) Then checkedRows.Add(r)
        Next

        If checkedRows.Count = 0 Then
            MessageBox.Show("Please check at least one book row to enrich.", "No Rows Checked")
            btnAiEnrichSelected.Enabled = True
            Me.Cursor = Cursors.Default
            Return
        End If

        pbScan.Minimum = 0
        pbScan.Maximum = checkedRows.Count
        pbScan.Value = 0

        ' Load optional Gemini API key from Settings table or environment
        Dim geminiKey As String = Program.GetSetting("GeminiApiKey", "").Trim()
        If String.IsNullOrEmpty(geminiKey) Then
            Dim envKey As String = Environment.GetEnvironmentVariable("GEMINI_API_KEY")
            If Not String.IsNullOrEmpty(envKey) Then geminiKey = envKey.Trim()
        End If

        For i As Integer = 0 To checkedRows.Count - 1
            Dim r As DataRow = checkedRows(i)
            pbScan.Value = i + 1
            Dim curTitle As String = r("Title").ToString().Trim()
            Dim curIsbn As String = r("ISBN").ToString().Trim()
            lblScanSummary.Text = String.Format("Enriching metadata & category ({0}/{1}): {2}...", i + 1, checkedRows.Count, curTitle)
            Application.DoEvents()

            Dim rowEnriched As Boolean = False

            ' Stage 2a: Google Books API
            Try
                Dim query As String = If(Not String.IsNullOrEmpty(curIsbn), "isbn:" & curIsbn, Uri.EscapeDataString(curTitle))
                Dim gUrl As String = "https://www.googleapis.com/books/v1/volumes?q=" & query & "&maxResults=1"
                Dim req As HttpWebRequest = DirectCast(WebRequest.Create(gUrl), HttpWebRequest)
                req.Timeout = 6000
                Using resp As HttpWebResponse = DirectCast(req.GetResponse(), HttpWebResponse)
                    Using sr As New StreamReader(resp.GetResponseStream(), Encoding.UTF8)
                        Dim json As String = sr.ReadToEnd()
                        If Not json.Contains("""totalItems"": 0") AndAlso json.Contains("""volumeInfo""") Then
                            Dim foundTitle As String = Regex.Match(json, """title"":\s*""([^""]+)""").Groups(1).Value
                            Dim foundAuthor As String = Regex.Match(json, """authors"":\s*\[\s*""([^""]+)""").Groups(1).Value
                            Dim foundCat As String = Regex.Match(json, """categories"":\s*\[\s*""([^""]+)""").Groups(1).Value
                            Dim foundIsbn As String = Regex.Match(json, """identifier"":\s*""(97[89]\d{10})""").Groups(1).Value

                            If Not String.IsNullOrEmpty(foundTitle) Then r("Title") = foundTitle
                            If Not String.IsNullOrEmpty(foundAuthor) Then r("Author") = foundAuthor
                            If Not String.IsNullOrEmpty(foundCat) Then r("Category") = foundCat
                            If String.IsNullOrEmpty(curIsbn) AndAlso Not String.IsNullOrEmpty(foundIsbn) Then r("ISBN") = foundIsbn
                            rowEnriched = True
                        End If
                    End Using
                End Using
            Catch
            End Try

            ' Stage 2b: OpenLibrary fallback if Google Books returned no match
            If Not rowEnriched Then
                Try
                    Dim olQuery As String = If(Not String.IsNullOrEmpty(curIsbn), "isbn=" & Uri.EscapeDataString(curIsbn), "q=" & Uri.EscapeDataString(curTitle))
                    Dim olUrl As String = "https://openlibrary.org/search.json?" & olQuery & "&limit=1"
                    Dim reqOl As HttpWebRequest = DirectCast(WebRequest.Create(olUrl), HttpWebRequest)
                    reqOl.Timeout = 6000
                    reqOl.UserAgent = "MyKLibrary/1.0"
                    Using respOl As HttpWebResponse = DirectCast(reqOl.GetResponse(), HttpWebResponse)
                        Using srOl As New StreamReader(respOl.GetResponseStream(), Encoding.UTF8)
                            Dim olJson As String = srOl.ReadToEnd()
                            If olJson.Contains("""docs"":") AndAlso Not olJson.Contains("""numFound"": 0") Then
                                Dim olTitle As String = Regex.Match(olJson, """title"":\s*""([^""]+)""").Groups(1).Value
                                Dim olAuthor As String = Regex.Match(olJson, """author_name"":\s*\[\s*""([^""]+)""").Groups(1).Value
                                Dim olSubj As String = Regex.Match(olJson, """subject"":\s*\[\s*""([^""]+)""").Groups(1).Value
                                Dim olIsbn As String = Regex.Match(olJson, """isbn"":\s*\[\s*""(97[89]\d{10}|\d{9}[\dXx])""").Groups(1).Value

                                If Not String.IsNullOrEmpty(olTitle) Then r("Title") = olTitle
                                If Not String.IsNullOrEmpty(olAuthor) AndAlso (r("Author").ToString() = "Unknown Author" OrElse String.IsNullOrEmpty(r("Author").ToString())) Then r("Author") = olAuthor
                                If Not String.IsNullOrEmpty(olSubj) AndAlso (r("Category").ToString() = "Reference" OrElse String.IsNullOrEmpty(r("Category").ToString())) Then r("Category") = olSubj
                                If String.IsNullOrEmpty(curIsbn) AndAlso Not String.IsNullOrEmpty(olIsbn) Then r("ISBN") = olIsbn
                                rowEnriched = True
                            End If
                        End Using
                    End Using
                Catch
                End Try
            End If

            ' Stage 2c: Optional Gemini AI category fallback when key is configured and category is still generic
            If Not String.IsNullOrEmpty(geminiKey) AndAlso (r("Category").ToString() = "Reference" OrElse String.IsNullOrEmpty(r("Category").ToString())) Then
                Try
                    Dim safeTitle As String = r("Title").ToString().Replace("\", "\\").Replace(vbCr, " ").Replace(vbLf, " ")
                    Dim gemUrl As String = "https://generativelanguage.googleapis.com/v1beta/models/gemini-2.0-flash:generateContent?key=" & Uri.EscapeDataString(geminiKey)
                    Dim promptText As String = "Pick exactly ONE category name from (Fiction, Non-Fiction, Science, History, Biography, Fantasy, Mystery, Philosophy, Psychology, Technology, Art, Education, Law, Medicine, Literature, Computers, Business, Economics, Reference) for the book titled: " & safeTitle & ". Reply with ONLY the single category word."
                    Dim bodyJson As String = "{""contents"":[{""parts"":[{""text"":""" & promptText.Replace("""", "\""") & """}]}]}"
                    Dim reqG As HttpWebRequest = DirectCast(WebRequest.Create(gemUrl), HttpWebRequest)
                    reqG.Method = "POST"
                    reqG.ContentType = "application/json"
                    reqG.Timeout = 7000
                    Dim bodyBytes As Byte() = Encoding.UTF8.GetBytes(bodyJson)
                    Using rs As Stream = reqG.GetRequestStream()
                        rs.Write(bodyBytes, 0, bodyBytes.Length)
                    End Using
                    Using respG As HttpWebResponse = DirectCast(reqG.GetResponse(), HttpWebResponse)
                        Using srG As New StreamReader(respG.GetResponseStream(), Encoding.UTF8)
                            Dim gJson As String = srG.ReadToEnd()
                            Dim mTxt = Regex.Match(gJson, """text"":\s*""([^""\\]+)""")
                            If mTxt.Success Then
                                Dim aiCat As String = mTxt.Groups(1).Value.Trim().Trim("."c)
                                If Not String.IsNullOrEmpty(aiCat) AndAlso aiCat.Length <= 30 Then
                                    r("Category") = aiCat
                                    rowEnriched = True
                                End If
                            End If
                        End Using
                    End Using
                Catch
                End Try
            End If

            If rowEnriched Then enrichedCount += 1
        Next

        lblScanSummary.Text = String.Format("Online Enrichment Complete: {0} of {1} checked books enriched with verified Author, Category & ISBN.", enrichedCount, checkedRows.Count)
        btnAiEnrichSelected.Enabled = True
        Me.Cursor = Cursors.Default
    End Sub

    Private Sub dgvPreview_CellFormatting(sender As Object, e As DataGridViewCellFormattingEventArgs)
        If e.RowIndex < 0 OrElse e.Value Is Nothing Then Return
        Dim colName As String = dgvPreview.Columns(e.ColumnIndex).Name
        If colName = "Status" Then
            Dim st As String = e.Value.ToString()
            If st = "New" Then
                e.CellStyle.BackColor = Color.FromArgb(220, 252, 231)
                e.CellStyle.ForeColor = Color.FromArgb(22, 101, 52)
                e.CellStyle.Font = New Font("Segoe UI Semibold", 8.5F, FontStyle.Bold)
            ElseIf st.StartsWith("Moved") Then
                e.CellStyle.BackColor = Color.FromArgb(254, 243, 199)
                e.CellStyle.ForeColor = Color.FromArgb(146, 64, 14)
                e.CellStyle.Font = New Font("Segoe UI Semibold", 8.5F, FontStyle.Bold)
            ElseIf st.Contains("Broken") Then
                e.CellStyle.BackColor = Color.FromArgb(254, 226, 226)
                e.CellStyle.ForeColor = Color.FromArgb(153, 27, 27)
                e.CellStyle.Font = New Font("Segoe UI Semibold", 8.5F, FontStyle.Bold)
            Else
                e.CellStyle.ForeColor = Color.Gray
            End If
        ElseIf colName = "Format" Then
            Dim fmt As String = e.Value.ToString().ToUpper()
            If fmt = "PDF" Then
                e.CellStyle.ForeColor = Color.FromArgb(185, 28, 28)
                e.CellStyle.Font = New Font("Segoe UI Semibold", 8.5F, FontStyle.Bold)
            ElseIf fmt = "EPUB" Then
                e.CellStyle.ForeColor = Color.FromArgb(6, 95, 70)
                e.CellStyle.Font = New Font("Segoe UI Semibold", 8.5F, FontStyle.Bold)
            Else
                e.CellStyle.ForeColor = Color.FromArgb(30, 64, 175)
                e.CellStyle.Font = New Font("Segoe UI Semibold", 8.5F, FontStyle.Bold)
            End If
        ElseIf colName = "Size" AndAlso Not IsDBNull(e.Value) Then
            Dim mbVal As Double = Convert.ToDouble(e.Value)
            Dim byteEst As Long = CLng(Math.Round(mbVal * 1048576.0R))
            e.Value = Program.FormatFileSize(byteEst)
            e.FormattingApplied = True
        End If
    End Sub

    Private Sub btnSelectAllNew_Click(sender As Object, e As EventArgs)
        For Each r As DataRow In dtPreview.Rows
            Dim st As String = r("Status").ToString()
            r("Import") = (st = "New" OrElse st.StartsWith("Moved"))
        Next
    End Sub

    Private Sub btnUnselectAll_Click(sender As Object, e As EventArgs)
        For Each r As DataRow In dtPreview.Rows
            r("Import") = False
        Next
    End Sub

    Private Sub btnOpenSelectedPreview_Click(sender As Object, e As EventArgs)
        If dgvPreview.SelectedRows.Count = 0 Then Return
        Dim fp As String = dgvPreview.SelectedRows(0).Cells("FilePath").Value.ToString()
        If File.Exists(fp) Then
            Try
                Process.Start(fp)
            Catch ex As Exception
                MessageBox.Show("Could not launch file: " & ex.Message)
            End Try
        Else
            MessageBox.Show("File does not exist at path: " & fp, "Broken Link", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        End If
    End Sub

    Private Sub btnOpenFolderPreview_Click(sender As Object, e As EventArgs)
        If dgvPreview.SelectedRows.Count = 0 Then Return
        Dim fp As String = dgvPreview.SelectedRows(0).Cells("FilePath").Value.ToString()
        If File.Exists(fp) Then
            Process.Start("explorer.exe", "/select,""" & fp & """")
        End If
    End Sub

    Private Sub btnImportSelected_Click(sender As Object, e As EventArgs)
        dgvPreview.EndEdit()
        Dim rowsToProcess As New List(Of DataRow)()
        For Each r As DataRow In dtPreview.Rows
            If CBool(r("Import")) Then rowsToProcess.Add(r)
        Next

        If rowsToProcess.Count = 0 Then
            MessageBox.Show("Please check at least one eBook in the table to import or update.", "Nothing Checked", MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return
        End If

        Dim targetLib As String = cmbTargetLibrary.Text.Trim()
        If String.IsNullOrEmpty(targetLib) Then targetLib = Program.currentLibrary

        Me.Cursor = Cursors.WaitCursor
        btnImportSelected.Enabled = False
        Dim importedCount As Integer = 0
        Dim relinkedCount As Integer = 0

        Try
            Using conn As New OleDbConnection(Program.connString)
                conn.Open()

                ' Ensure target library exists
                Try
                    Using cmdLib As New OleDbCommand("INSERT INTO Libraries (LibName) VALUES (?)", conn)
                        cmdLib.Parameters.AddWithValue("?", targetLib)
                        cmdLib.ExecuteNonQuery()
                    End Using
                Catch
                End Try

                For Each r As DataRow In rowsToProcess
                    Dim status As String = r("Status").ToString()
                    Dim fmt As String = r("Format").ToString()
                    Dim title As String = r("Title").ToString().Trim()
                    Dim author As String = r("Author").ToString().Trim()
                    Dim category As String = r("Category").ToString().Trim()
                    Dim isbn As String = r("ISBN").ToString().Trim()
                    Dim fp As String = r("FilePath").ToString().Trim()
                    Dim fHash As String = r("FileHash").ToString().Trim()
                    Dim fSize As Long = Convert.ToInt64(r("FileSizeBytes"))
                    Dim existingId As Integer = Convert.ToInt32(r("ExistingBookID"))

                    If String.IsNullOrEmpty(title) Then title = Path.GetFileNameWithoutExtension(fp)
                    If String.IsNullOrEmpty(author) Then author = "Unknown Author"
                    If String.IsNullOrEmpty(category) Then category = "Reference"

                    ' Optional consolidation into central My K Library\eBooks\<Category>\ folder
                    If chkConsolidateFiles.Checked AndAlso File.Exists(fp) Then
                        Try
                            Dim safeCat As String = Regex.Replace(category, "[\\/:*?""<>|]", "_")
                            Dim centralDir As String = Path.Combine(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "eBooks"), safeCat)
                            If Not Directory.Exists(centralDir) Then Directory.CreateDirectory(centralDir)
                            Dim destPath As String = Path.Combine(centralDir, Path.GetFileName(fp))
                            If Not fp.Equals(destPath, StringComparison.OrdinalIgnoreCase) Then
                                If cmbConsolidateMode.SelectedIndex = 1 Then
                                    If Not File.Exists(destPath) Then File.Move(fp, destPath)
                                    fp = destPath
                                Else
                                    File.Copy(fp, destPath, True)
                                    fp = destPath
                                End If
                            End If
                        Catch
                        End Try
                    End If

                    Dim catIdObj As Object = Program.EnsureCategoryId(conn, category)
                    Dim linkStat As String = If(File.Exists(fp), "Linked", "Broken Link")

                    If existingId > 0 Then
                        ' Auto-Relink / Update existing record
                        Dim sqlU As String = "UPDATE Books SET Title=?, Author=?, Genre=?, CategoryID=?, ISBN=?, BookFormat=?, FilePath=?, FileHash=?, FileSizeBytes=?, LinkStatus=?, IsEBook=True, EditedBy=? WHERE ID=?"
                        Using cmdU As New OleDbCommand(sqlU, conn)
                            cmdU.Parameters.AddWithValue("?", title)
                            cmdU.Parameters.AddWithValue("?", author)
                            cmdU.Parameters.AddWithValue("?", category)
                            cmdU.Parameters.AddWithValue("?", catIdObj)
                            cmdU.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(isbn), DBNull.Value, isbn))
                            cmdU.Parameters.AddWithValue("?", fmt)
                            cmdU.Parameters.AddWithValue("?", fp)
                            cmdU.Parameters.AddWithValue("?", fHash)
                            cmdU.Parameters.AddWithValue("?", CInt(Math.Min(fSize, Integer.MaxValue)))
                            cmdU.Parameters.AddWithValue("?", linkStat)
                            cmdU.Parameters.AddWithValue("?", Program.SessionUser)
                            cmdU.Parameters.AddWithValue("?", existingId)
                            cmdU.ExecuteNonQuery()
                        End Using
                        relinkedCount += 1
                    Else
                        ' Insert new digital book record
                        Dim sqlI As String = "INSERT INTO Books (Title, Author, Genre, CategoryID, ISBN, BookFormat, FilePath, FileHash, FileSizeBytes, LinkStatus, IsEBook, LibraryName, AddedBy) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, True, ?, ?)"
                        Using cmdI As New OleDbCommand(sqlI, conn)
                            cmdI.Parameters.AddWithValue("?", title)
                            cmdI.Parameters.AddWithValue("?", author)
                            cmdI.Parameters.AddWithValue("?", category)
                            cmdI.Parameters.AddWithValue("?", catIdObj)
                            cmdI.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(isbn), DBNull.Value, isbn))
                            cmdI.Parameters.AddWithValue("?", fmt)
                            cmdI.Parameters.AddWithValue("?", fp)
                            cmdI.Parameters.AddWithValue("?", fHash)
                            cmdI.Parameters.AddWithValue("?", CInt(Math.Min(fSize, Integer.MaxValue)))
                            cmdI.Parameters.AddWithValue("?", linkStat)
                            cmdI.Parameters.AddWithValue("?", targetLib)
                            cmdI.Parameters.AddWithValue("?", Program.SessionUser)
                            cmdI.ExecuteNonQuery()
                        End Using
                        importedCount += 1
                    End If

                    r("Status") = "Linked (Saved)"
                    r("Import") = False

                    If chkSyncSupabase.Checked Then
                        Program.SyncBookToSupabaseAsync(title, author, category, isbn, targetLib, fmt, fp, fHash, fSize, linkStat, "", "")
                    End If
                Next
            End Using

            Program.currentLibrary = targetLib
            MessageBox.Show(String.Format("Digital Library updated successfully!" & vbCrLf & vbCrLf & "• Newly Imported eBooks: {0}" & vbCrLf & "• Auto-Relinked / Updated eBooks: {1}" & vbCrLf & "• Active Library: {2}", importedCount, relinkedCount, targetLib), "eBook Library Updated", MessageBoxButtons.OK, MessageBoxIcon.Information)
        Catch ex As Exception
            MessageBox.Show("Error importing eBooks: " & ex.Message, "Import Error", MessageBoxButtons.OK, MessageBoxIcon.Error)
        Finally
            btnImportSelected.Enabled = True
            Me.Cursor = Cursors.Default
        End Try
    End Sub

    Private Sub btnCopySelectedToFolder_Click(sender As Object, e As EventArgs)
        If dtPreview.Rows.Count = 0 Then
            MessageBox.Show("Please run a scan first so there are eBooks to copy.", "No Books Available", MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return
        End If

        dgvPreview.EndEdit()
        Dim rowsToCopy As New List(Of DataRow)()
        For Each r As DataRow In dtPreview.Rows
            If CBool(r("Import")) Then rowsToCopy.Add(r)
        Next

        ' Fall back to highlighted rows when no rows are checked
        If rowsToCopy.Count = 0 AndAlso dgvPreview.SelectedRows.Count > 0 Then
            For Each dgvRow As DataGridViewRow In dgvPreview.SelectedRows
                Dim drv As DataRowView = TryCast(dgvRow.DataBoundItem, DataRowView)
                If drv IsNot Nothing AndAlso drv.Row IsNot Nothing AndAlso Not rowsToCopy.Contains(drv.Row) Then
                    rowsToCopy.Add(drv.Row)
                End If
            Next
        End If

        If rowsToCopy.Count = 0 Then
            MessageBox.Show("Please check at least one eBook (or select rows) to copy to a folder.", "No Books Selected", MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return
        End If

        Dim lastDest As String = Program.GetSetting("LastCopyDestFolder", "")
        Using dlg As New FolderTreeDialog(rowsToCopy.Count, lastDest)
            If dlg.ShowDialog(Me) <> DialogResult.OK Then Return

            Dim destRoot As String = dlg.SelectedFolder
            Program.SaveSetting("LastCopyDestFolder", destRoot)

            Me.Cursor = Cursors.WaitCursor
            btnCopySelectedToFolder.Enabled = False
            pbScan.Style = ProgressBarStyle.Continuous
            pbScan.Minimum = 0
            pbScan.Maximum = rowsToCopy.Count
            pbScan.Value = 0

            Dim copiedCount As Integer = 0
            Dim skippedCount As Integer = 0
            Dim missingCount As Integer = 0
            Dim errorList As New List(Of String)()

            For i As Integer = 0 To rowsToCopy.Count - 1
                Dim r As DataRow = rowsToCopy(i)
                pbScan.Value = i + 1
                Dim srcPath As String = r("FilePath").ToString().Trim()
                Dim cat As String = r("Category").ToString().Trim()
                If String.IsNullOrEmpty(cat) Then cat = "Uncategorized"

                lblScanSummary.Text = String.Format("Copying eBooks ({0}/{1}): {2}...", i + 1, rowsToCopy.Count, Path.GetFileName(srcPath))
                Application.DoEvents()

                If String.IsNullOrEmpty(srcPath) OrElse Not File.Exists(srcPath) Then
                    missingCount += 1
                    Continue For
                End If

                Try
                    Dim targetDir As String = destRoot
                    If dlg.GroupByCategory Then
                        Dim safeCat As String = Regex.Replace(cat, "[\\/:*?""<>|]", "_")
                        targetDir = Path.Combine(destRoot, safeCat)
                    End If
                    If Not Directory.Exists(targetDir) Then Directory.CreateDirectory(targetDir)

                    Dim srcDirNorm As String = Path.GetFullPath(Path.GetDirectoryName(srcPath)).TrimEnd("\"c)
                    Dim dstDirNorm As String = Path.GetFullPath(targetDir).TrimEnd("\"c)
                    If srcDirNorm.Equals(dstDirNorm, StringComparison.OrdinalIgnoreCase) Then
                        skippedCount += 1
                        Continue For
                    End If

                    Dim destPath As String = Program.GetUniqueDestPath(targetDir, Path.GetFileName(srcPath))
                    File.Copy(srcPath, destPath, False)
                    copiedCount += 1

                    If dlg.UpdatePreviewPaths Then
                        r("FilePath") = destPath
                    End If
                Catch ex As Exception
                    errorList.Add(Path.GetFileName(srcPath) & ": " & ex.Message)
                End Try
            Next

            btnCopySelectedToFolder.Enabled = True
            Me.Cursor = Cursors.Default

            lblScanSummary.Text = String.Format("Copy Complete: {0} copied, {1} skipped (already in folder), {2} missing, {3} errors.", copiedCount, skippedCount, missingCount, errorList.Count)

            Dim msg As String = String.Format(
                "Finished copying selected eBooks!" & vbCrLf & vbCrLf &
                "• Destination: {0}" & vbCrLf &
                "• Copied Files: {1}" & vbCrLf &
                "• Skipped (Already There): {2}" & vbCrLf &
                "• Missing Source Files: {3}" & vbCrLf &
                "• Errors: {4}",
                destRoot, copiedCount, skippedCount, missingCount, errorList.Count)

            If errorList.Count > 0 Then
                msg &= vbCrLf & vbCrLf & "First error: " & errorList(0)
            End If

            msg &= vbCrLf & vbCrLf & "Open the destination folder in Windows Explorer now?"
            If MessageBox.Show(msg, "Copy Complete", MessageBoxButtons.YesNo, MessageBoxIcon.Information) = DialogResult.Yes Then
                Try
                    Process.Start("explorer.exe", """" & destRoot & """")
                Catch
                End Try
            End If
        End Using
    End Sub
End Class

' ======================================================================
' CLASS: FolderTreeDialog
' Description: Expandable PC Tree Folder Picker with inline 'New Subfolder'
' creation for copying selected eBooks.
' ======================================================================
Public Class FolderTreeDialog
    Inherits Form

    Public Property SelectedFolder As String = ""
    Public Property GroupByCategory As Boolean = False
    Public Property UpdatePreviewPaths As Boolean = True

    Private _itemCount As Integer
    Private _initialFolder As String
    Private tvFolders As TreeView
    Private txtSelectedPath As TextBox
    Private btnNewSubfolder As Button
    Private chkGroupByCategory As CheckBox
    Private chkUpdatePreviewPaths As CheckBox
    Private btnConfirmCopy As Button
    Private btnCancel As Button

    Public Sub New(itemCount As Integer, Optional initialFolder As String = "")
        _itemCount = itemCount
        _initialFolder = If(initialFolder, "").Trim()
        InitializeComponent()
        PopulateRootTree()

        Dim startPath As String = _initialFolder
        If String.IsNullOrEmpty(startPath) OrElse Not Directory.Exists(startPath) Then
            startPath = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        End If
        txtSelectedPath.Text = startPath
        SelectPathInTree(startPath)
        ThemeManager.ApplyTheme(Me)
    End Sub

    Private Sub InitializeComponent()
        Me.Text = "Copy Selected eBooks — Select Destination Folder"
        Me.Size = New Size(640, 540)
        Me.MinimumSize = New Size(520, 440)
        Me.StartPosition = FormStartPosition.CenterParent
        Me.Font = New Font("Segoe UI", Program.BaseFontSize)

        Dim pnlTop As New Panel() With {
            .Name = "pnlTopBanner",
            .Dock = DockStyle.Top,
            .Height = 62,
            .BackColor = Color.FromArgb(30, 41, 59),
            .Padding = New Padding(14, 10, 14, 10)
        }
        Me.Controls.Add(pnlTop)

        Dim lblHead As New Label() With {
            .Text = String.Format("📁 Copy {0} Selected eBook(s) to Folder", _itemCount),
            .ForeColor = Color.White,
            .Font = New Font("Segoe UI Semibold", 11.5F, FontStyle.Bold),
            .Location = New Point(14, 8),
            .AutoSize = True
        }
        pnlTop.Controls.Add(lblHead)

        Dim lblSub As New Label() With {
            .Text = "Browse your drives/folders below or click '➕ New Subfolder' to organize into a new folder.",
            .ForeColor = Color.FromArgb(148, 163, 184),
            .Font = New Font("Segoe UI", 8.5F),
            .Location = New Point(16, 34),
            .AutoSize = True
        }
        pnlTop.Controls.Add(lblSub)

        Dim pnlBottom As New Panel() With {
            .Dock = DockStyle.Bottom,
            .Height = 98,
            .Width = 624,
            .BackColor = Color.FromArgb(241, 245, 249),
            .Padding = New Padding(12, 8, 12, 8)
        }
        Me.Controls.Add(pnlBottom)

        chkGroupByCategory = New CheckBox() With {
            .Text = "Group copied files into <Category> subfolders",
            .Checked = False,
            .Location = New Point(14, 8),
            .AutoSize = True
        }
        pnlBottom.Controls.Add(chkGroupByCategory)

        chkUpdatePreviewPaths = New CheckBox() With {
            .Text = "Update preview FilePath to the new copied location",
            .Checked = True,
            .Location = New Point(14, 32),
            .AutoSize = True
        }
        pnlBottom.Controls.Add(chkUpdatePreviewPaths)

        btnConfirmCopy = New Button() With {
            .Text = String.Format("📋 Copy {0} File(s) Here", _itemCount),
            .Location = New Point(pnlBottom.ClientSize.Width - 285, 56),
            .Width = 175,
            .Height = 32,
            .Anchor = AnchorStyles.Top Or AnchorStyles.Right,
            .FlatStyle = FlatStyle.Flat,
            .BackColor = Color.FromArgb(22, 163, 74),
            .ForeColor = Color.White,
            .Font = New Font("Segoe UI Semibold", 9.0F, FontStyle.Bold),
            .Cursor = Cursors.Hand
        }
        btnConfirmCopy.FlatAppearance.BorderSize = 0
        AddHandler btnConfirmCopy.Click, AddressOf btnConfirmCopy_Click
        pnlBottom.Controls.Add(btnConfirmCopy)

        btnCancel = New Button() With {
            .Text = "Cancel",
            .Location = New Point(pnlBottom.ClientSize.Width - 102, 56),
            .Width = 88,
            .Height = 32,
            .Anchor = AnchorStyles.Top Or AnchorStyles.Right,
            .FlatStyle = FlatStyle.Flat,
            .BackColor = Color.FromArgb(120, 144, 156),
            .ForeColor = Color.White
        }
        btnCancel.FlatAppearance.BorderSize = 0
        AddHandler btnCancel.Click, Sub()
                                       Me.DialogResult = DialogResult.Cancel
                                       Me.Close()
                                   End Sub
        pnlBottom.Controls.Add(btnCancel)

        Dim pnlCenter As New Panel() With {
            .Dock = DockStyle.Fill,
            .Padding = New Padding(12, 8, 12, 8)
        }
        Me.Controls.Add(pnlCenter)

        pnlTop.SendToBack()
        pnlBottom.SendToBack()
        pnlCenter.BringToFront()

        Dim pnlPathBar As New Panel() With {
            .Dock = DockStyle.Top,
            .Height = 40,
            .Width = 600
        }
        pnlCenter.Controls.Add(pnlPathBar)

        Dim lblDest As New Label() With {
            .Text = "Destination:",
            .Location = New Point(0, 9),
            .AutoSize = True,
            .Font = New Font("Segoe UI Semibold", 9.0F, FontStyle.Bold)
        }
        pnlPathBar.Controls.Add(lblDest)

        txtSelectedPath = New TextBox() With {
            .Location = New Point(86, 6),
            .Width = pnlPathBar.ClientSize.Width - 228,
            .Anchor = AnchorStyles.Top Or AnchorStyles.Left Or AnchorStyles.Right
        }
        pnlPathBar.Controls.Add(txtSelectedPath)

        btnNewSubfolder = New Button() With {
            .Text = "➕ New Subfolder",
            .Location = New Point(pnlPathBar.ClientSize.Width - 134, 4),
            .Width = 134,
            .Height = 28,
            .Anchor = AnchorStyles.Top Or AnchorStyles.Right,
            .FlatStyle = FlatStyle.Flat,
            .BackColor = Color.FromArgb(37, 99, 235),
            .ForeColor = Color.White,
            .Font = New Font("Segoe UI Semibold", 8.5F, FontStyle.Bold),
            .Cursor = Cursors.Hand
        }
        btnNewSubfolder.FlatAppearance.BorderSize = 0
        AddHandler btnNewSubfolder.Click, AddressOf btnNewSubfolder_Click
        pnlPathBar.Controls.Add(btnNewSubfolder)

        tvFolders = New TreeView() With {
            .Dock = DockStyle.Fill,
            .HideSelection = False,
            .ShowLines = True,
            .ShowPlusMinus = True,
            .ItemHeight = 24
        }
        AddHandler tvFolders.BeforeExpand, AddressOf tvFolders_BeforeExpand
        AddHandler tvFolders.AfterSelect, AddressOf tvFolders_AfterSelect
        pnlCenter.Controls.Add(tvFolders)

        pnlPathBar.SendToBack()
        tvFolders.BringToFront()
    End Sub

    Private Function IsRealFolderNode(n As TreeNode) As Boolean
        If n Is Nothing OrElse n.Tag Is Nothing Then Return False
        Dim t As String = n.Tag.ToString()
        Return t <> "__ROOT__" AndAlso t <> "__DUMMY__"
    End Function

    Private Function HasSubDirectoriesSafe(dirPath As String) As Boolean
        Try
            For Each subDir As String In Directory.GetDirectories(dirPath)
                Dim dName As String = Path.GetFileName(subDir)
                If String.IsNullOrEmpty(dName) OrElse dName.StartsWith("$") Then Continue For
                Return True
            Next
        Catch
        End Try
        Return False
    End Function

    Private Function CreateFolderNode(label As String, fullPath As String) As TreeNode
        Dim node As New TreeNode(label) With {.Tag = fullPath}
        If HasSubDirectoriesSafe(fullPath) Then
            node.Nodes.Add(New TreeNode("Loading...") With {.Tag = "__DUMMY__"})
        End If
        Return node
    End Function

    Private Sub PopulateRootTree()
        tvFolders.Nodes.Clear()

        Dim quickNode As New TreeNode("⭐ Quick Access") With {.Tag = "__ROOT__"}
        Dim docs As String = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        Dim desk As String = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
        Dim downloads As String = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")

        If Directory.Exists(desk) Then quickNode.Nodes.Add(CreateFolderNode("Desktop", desk))
        If Directory.Exists(docs) Then quickNode.Nodes.Add(CreateFolderNode("Documents", docs))
        If Directory.Exists(downloads) Then quickNode.Nodes.Add(CreateFolderNode("Downloads", downloads))
        tvFolders.Nodes.Add(quickNode)
        quickNode.Expand()

        Dim pcNode As New TreeNode("💻 This PC") With {.Tag = "__ROOT__"}
        For Each drv As DriveInfo In DriveInfo.GetDrives()
            If drv.IsReady AndAlso (drv.DriveType = DriveType.Fixed OrElse drv.DriveType = DriveType.Removable OrElse drv.DriveType = DriveType.Network) Then
                Dim volLabel As String = ""
                Try
                    volLabel = drv.VolumeLabel
                Catch
                End Try
                Dim disp As String = If(String.IsNullOrEmpty(volLabel), drv.Name.TrimEnd("\"c), String.Format("{0} ({1})", volLabel, drv.Name.TrimEnd("\"c)))
                pcNode.Nodes.Add(CreateFolderNode(disp, drv.RootDirectory.FullName))
            End If
        Next
        tvFolders.Nodes.Add(pcNode)
        pcNode.Expand()
    End Sub

    Private Sub PopulateSubFolders(parentNode As TreeNode, dirPath As String)
        parentNode.Nodes.Clear()
        Try
            Dim dirs As New List(Of String)(Directory.GetDirectories(dirPath))
            dirs.Sort(StringComparer.OrdinalIgnoreCase)
            For Each subDir As String In dirs
                Try
                    Dim di As New DirectoryInfo(subDir)
                    If di.Name.StartsWith("$") OrElse di.Name.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase) Then Continue For
                    If (di.Attributes And FileAttributes.System) = FileAttributes.System Then Continue For
                    parentNode.Nodes.Add(CreateFolderNode(di.Name, di.FullName))
                Catch
                End Try
            Next
        Catch
        End Try
    End Sub

    Private Sub tvFolders_BeforeExpand(sender As Object, e As TreeViewCancelEventArgs)
        If Not IsRealFolderNode(e.Node) Then Return
        If e.Node.Nodes.Count = 1 AndAlso e.Node.Nodes(0).Tag IsNot Nothing AndAlso e.Node.Nodes(0).Tag.ToString() = "__DUMMY__" Then
            PopulateSubFolders(e.Node, e.Node.Tag.ToString())
        End If
    End Sub

    Private Sub tvFolders_AfterSelect(sender As Object, e As TreeViewEventArgs)
        If IsRealFolderNode(e.Node) Then
            txtSelectedPath.Text = e.Node.Tag.ToString()
        End If
    End Sub

    Private Sub SelectPathInTree(targetPath As String)
        If String.IsNullOrEmpty(targetPath) OrElse Not Directory.Exists(targetPath) Then Return
        Try
            Dim fullNorm As String = Path.GetFullPath(targetPath)
            Dim rootPath As String = Path.GetPathRoot(fullNorm)
            If String.IsNullOrEmpty(rootPath) Then Return

            Dim pcNode As TreeNode = Nothing
            For Each topNode As TreeNode In tvFolders.Nodes
                If topNode.Text.Contains("This PC") Then
                    pcNode = topNode
                    Exit For
                End If
            Next
            If pcNode Is Nothing Then Return
            pcNode.Expand()

            Dim curNode As TreeNode = Nothing
            For Each drvNode As TreeNode In pcNode.Nodes
                If IsRealFolderNode(drvNode) AndAlso drvNode.Tag.ToString().Equals(rootPath, StringComparison.OrdinalIgnoreCase) Then
                    curNode = drvNode
                    Exit For
                End If
            Next
            If curNode Is Nothing Then Return

            Dim rel As String = fullNorm.Substring(rootPath.Length).Trim("\"c)
            If Not String.IsNullOrEmpty(rel) Then
                Dim segments As String() = rel.Split("\"c)
                For Each seg As String In segments
                    If curNode.Nodes.Count = 1 AndAlso curNode.Nodes(0).Tag IsNot Nothing AndAlso curNode.Nodes(0).Tag.ToString() = "__DUMMY__" Then
                        PopulateSubFolders(curNode, curNode.Tag.ToString())
                    End If
                    curNode.Expand()
                    Dim nextNode As TreeNode = Nothing
                    For Each child As TreeNode In curNode.Nodes
                        If IsRealFolderNode(child) AndAlso Path.GetFileName(child.Tag.ToString()).Equals(seg, StringComparison.OrdinalIgnoreCase) Then
                            nextNode = child
                            Exit For
                        End If
                    Next
                    If nextNode Is Nothing Then Exit For
                    curNode = nextNode
                Next
            End If

            tvFolders.SelectedNode = curNode
            curNode.EnsureVisible()
        Catch
        End Try
    End Sub

    Private Sub btnNewSubfolder_Click(sender As Object, e As EventArgs)
        Dim baseDir As String = txtSelectedPath.Text.Trim()
        If String.IsNullOrEmpty(baseDir) OrElse Not Directory.Exists(baseDir) Then
            MessageBox.Show("Please select an existing parent folder first.", "Invalid Parent Folder", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return
        End If

        Dim rawName As String = Interaction.InputBox(
            "Enter a name for the new subfolder inside:" & vbCrLf & baseDir,
            "Create New Subfolder",
            "Selected eBooks")
        If String.IsNullOrEmpty(rawName) OrElse String.IsNullOrEmpty(rawName.Trim()) Then Return

        Dim cleanName As String = rawName.Trim()
        For Each badChar As Char In Path.GetInvalidFileNameChars()
            cleanName = cleanName.Replace(badChar, "_"c)
        Next
        If String.IsNullOrEmpty(cleanName) Then Return

        Try
            Dim newDir As String = Path.Combine(baseDir, cleanName)
            If Not Directory.Exists(newDir) Then
                Directory.CreateDirectory(newDir)
            End If

            ' Refresh selected node if it matches baseDir, then navigate tree to newDir
            If IsRealFolderNode(tvFolders.SelectedNode) AndAlso tvFolders.SelectedNode.Tag.ToString().TrimEnd("\"c).Equals(baseDir.TrimEnd("\"c), StringComparison.OrdinalIgnoreCase) Then
                PopulateSubFolders(tvFolders.SelectedNode, tvFolders.SelectedNode.Tag.ToString())
                tvFolders.SelectedNode.Expand()
            End If
            txtSelectedPath.Text = newDir
            SelectPathInTree(newDir)
        Catch ex As Exception
            MessageBox.Show("Could not create subfolder: " & ex.Message, "Folder Error", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    Private Sub btnConfirmCopy_Click(sender As Object, e As EventArgs)
        Dim dest As String = txtSelectedPath.Text.Trim()
        If String.IsNullOrEmpty(dest) Then
            MessageBox.Show("Please select or enter a destination folder.", "Destination Required", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return
        End If

        Try
            If Not Directory.Exists(dest) Then
                If MessageBox.Show("The folder does not exist yet:" & vbCrLf & dest & vbCrLf & vbCrLf & "Create it now?", "Create Folder", MessageBoxButtons.YesNo, MessageBoxIcon.Question) <> DialogResult.Yes Then
                    Return
                End If
                Directory.CreateDirectory(dest)
            End If
            SelectedFolder = dest
            GroupByCategory = chkGroupByCategory.Checked
            UpdatePreviewPaths = chkUpdatePreviewPaths.Checked
            Me.DialogResult = DialogResult.OK
            Me.Close()
        Catch ex As Exception
            MessageBox.Show("Invalid destination folder: " & ex.Message, "Folder Error", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub
End Class
' ======================================================================
' CLASS: BookEditorForm
' Description: Large, tabbed popup dialog to add/edit books (including Digital eBook & File Link tab).
' ======================================================================
Public Class BookEditorForm
    Inherits Form
    Private _bookId As Integer
    Private tabCtrl As TabControl
    Private tpBasic As TabPage
    Private tpDigital As TabPage
    Private tpAuthors As TabPage
    Private tpTech As TabPage
    Private tpDescCovers As TabPage
    Private tpLookup As TabPage
    
    ' Basic info controls
    Private txtTitle As TextBox
    Private txtAuthor As TextBox
    Private cmbCategory As ComboBox
    Private txtPublisher As TextBox
    Private txtPubYear As TextBox
    Private txtPages As TextBox
    Private txtISBN As TextBox
    Private txtSeries As TextBox
    Private txtCopyNum As TextBox

    ' Digital eBook & File Link controls
    Private cmbBookFormat As ComboBox
    Private txtFilePath As TextBox
    Private btnBrowseFile As Button
    Private btnOpenFileInEditor As Button
    Private btnOpenFolderInEditor As Button
    Private txtExternalUrl As TextBox
    Private lblFileHashVal As Label
    Private lblFileSizeVal As Label
    Private lblLinkStatusVal As Label
    
    ' Co-Authors controls
    Private txtCoAuthors As TextBox
    Private txtAuthors2To10(8) As TextBox
    
    ' Technical details
    Private txtLanguage As TextBox
    Private txtWeight As TextBox
    Private txtDimensions As TextBox
    Private txtLCCN As TextBox
    Private txtOCLC As TextBox
    Private txtSubjects As TextBox
    
    ' Description & Covers
    Private txtDescription As TextBox
    Private txtCoverPath As TextBox
    Private txtBackPath As TextBox
    Private pbCover As PictureBox
    Private pbBack As PictureBox
    Private btnBrowseCover As Button
    Private btnBrowseBack As Button
    
    ' Lookup controls
    Private txtScannerInput As TextBox
    Private btnGoogleLookup As Button
    Private btnGeminiLookup As Button
    Private lblLookupStatus As Label
    
    ' Footer buttons
    Private btnSave As Button
    Private btnCancel As Button
    Private lblFormStatus As Label

    Private _currentFileHash As String = ""
    Private _currentFileSize As Long = 0

    Public Sub New(bookId As Integer)
        _bookId = bookId
        InitializeComponent()
        LoadCategories()
        If _bookId > 0 Then
            LoadBookData()
        Else
            lblFormStatus.Text = "Mode: New Book"
            lblFormStatus.ForeColor = Color.Green
        End If
        
        If Program.IsLocked Then
            DisableEditing()
            lblFormStatus.Text = "Database Locked (Read-Only)"
            lblFormStatus.ForeColor = Color.Red
        End If
        ThemeManager.ApplyTheme(Me)
    End Sub
    
    Private Sub InitializeComponent()
        Me.Text = If(_bookId > 0, "Edit Book & File Link Details", "Add New Book / eBook")
        Me.Size = New Size(870, 630)
        Me.StartPosition = FormStartPosition.CenterParent
        Me.FormBorderStyle = FormBorderStyle.FixedDialog
        Me.MaximizeBox = False
        Me.MinimizeBox = False
        Me.Font = New Font("Segoe UI", Program.BaseFontSize)
        
        ' Tab Control
        tabCtrl = New TabControl() With {.Dock = DockStyle.Fill}
        
        ' Tab 1: Basic Info
        tpBasic = New TabPage("Basic Information")
        Dim glBasic As New TableLayoutPanel() With {
            .ColumnCount = 2, .RowCount = 9, 
            .Dock = DockStyle.Fill, .Padding = New Padding(15),
            .AutoScroll = True
        }
        glBasic.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 30.0F))
        glBasic.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 70.0F))
        
        glBasic.Controls.Add(New Label() With {.Text = "Title *:", .Anchor = AnchorStyles.Left, .AutoSize = True}, 0, 0)
        txtTitle = New TextBox() With {.Width = 400}
        glBasic.Controls.Add(txtTitle, 1, 0)
        
        glBasic.Controls.Add(New Label() With {.Text = "Primary Author *:", .Anchor = AnchorStyles.Left, .AutoSize = True}, 0, 1)
        txtAuthor = New TextBox() With {.Width = 400}
        glBasic.Controls.Add(txtAuthor, 1, 1)
        
        glBasic.Controls.Add(New Label() With {.Text = "Category / Genre:", .Anchor = AnchorStyles.Left, .AutoSize = True}, 0, 2)
        cmbCategory = New ComboBox() With {.Width = 250, .DropDownStyle = ComboBoxStyle.DropDown}
        glBasic.Controls.Add(cmbCategory, 1, 2)
        
        glBasic.Controls.Add(New Label() With {.Text = "Publisher:", .Anchor = AnchorStyles.Left, .AutoSize = True}, 0, 3)
        txtPublisher = New TextBox() With {.Width = 400}
        glBasic.Controls.Add(txtPublisher, 1, 3)
        
        glBasic.Controls.Add(New Label() With {.Text = "Publication Year:", .Anchor = AnchorStyles.Left, .AutoSize = True}, 0, 4)
        txtPubYear = New TextBox() With {.Width = 100}
        glBasic.Controls.Add(txtPubYear, 1, 4)
        
        glBasic.Controls.Add(New Label() With {.Text = "Pages:", .Anchor = AnchorStyles.Left, .AutoSize = True}, 0, 5)
        txtPages = New TextBox() With {.Width = 100}
        glBasic.Controls.Add(txtPages, 1, 5)
        
        glBasic.Controls.Add(New Label() With {.Text = "ISBN:", .Anchor = AnchorStyles.Left, .AutoSize = True}, 0, 6)
        txtISBN = New TextBox() With {.Width = 250}
        glBasic.Controls.Add(txtISBN, 1, 6)
        
        glBasic.Controls.Add(New Label() With {.Text = "Series:", .Anchor = AnchorStyles.Left, .AutoSize = True}, 0, 7)
        txtSeries = New TextBox() With {.Width = 250}
        glBasic.Controls.Add(txtSeries, 1, 7)
        
        glBasic.Controls.Add(New Label() With {.Text = "Copy Number:", .Anchor = AnchorStyles.Left, .AutoSize = True}, 0, 8)
        txtCopyNum = New TextBox() With {.Width = 100}
        glBasic.Controls.Add(txtCopyNum, 1, 8)
        
        tpBasic.Controls.Add(glBasic)
        tabCtrl.TabPages.Add(tpBasic)

        ' Tab 2: Digital eBook & File Links
        tpDigital = New TabPage("📱 Digital File & Links")
        Dim pnlDig As New Panel() With {.Dock = DockStyle.Fill, .Padding = New Padding(20)}

        pnlDig.Controls.Add(New Label() With {.Text = "Book Format:", .Location = New Point(20, 20), .AutoSize = True, .Font = New Font("Segoe UI Semibold", 9.5F, FontStyle.Bold)})
        cmbBookFormat = New ComboBox() With {.Location = New Point(200, 17), .Width = 200, .DropDownStyle = ComboBoxStyle.DropDownList}
        cmbBookFormat.Items.AddRange(New String() {"Physical", "PDF", "EPUB", "MOBI", "AZW3", "DJVU"})
        cmbBookFormat.SelectedIndex = 0
        pnlDig.Controls.Add(cmbBookFormat)

        pnlDig.Controls.Add(New Label() With {.Text = "Local PC File Path:", .Location = New Point(20, 62), .AutoSize = True, .Font = New Font("Segoe UI Semibold", 9.5F, FontStyle.Bold)})
        txtFilePath = New TextBox() With {.Location = New Point(20, 86), .Width = 650}
        AddHandler txtFilePath.TextChanged, AddressOf UpdateDigitalFileState
        pnlDig.Controls.Add(txtFilePath)

        btnBrowseFile = New Button() With {
            .Text = "📁 Browse PC...",
            .Location = New Point(680, 84),
            .Width = 130,
            .Height = 28,
            .BackColor = Color.FromArgb(37, 99, 235),
            .ForeColor = Color.White,
            .FlatStyle = FlatStyle.Flat
        }
        btnBrowseFile.FlatAppearance.BorderSize = 0
        AddHandler btnBrowseFile.Click, AddressOf BrowseDigitalFileClick
        pnlDig.Controls.Add(btnBrowseFile)

        btnOpenFileInEditor = New Button() With {
            .Text = "📖 Open Book in Reader",
            .Location = New Point(20, 125),
            .Width = 190,
            .Height = 34,
            .BackColor = Color.FromArgb(13, 148, 136),
            .ForeColor = Color.White,
            .FlatStyle = FlatStyle.Flat
        }
        btnOpenFileInEditor.FlatAppearance.BorderSize = 0
        AddHandler btnOpenFileInEditor.Click, Sub()
            If Not String.IsNullOrEmpty(txtFilePath.Text) AndAlso File.Exists(txtFilePath.Text) Then
                Process.Start(txtFilePath.Text)
            Else
                MessageBox.Show("Local file not found at specified path.", "File Not Found")
            End If
        End Sub
        pnlDig.Controls.Add(btnOpenFileInEditor)

        btnOpenFolderInEditor = New Button() With {
            .Text = "📂 Show in Windows Explorer",
            .Location = New Point(220, 125),
            .Width = 210,
            .Height = 34,
            .BackColor = Color.FromArgb(71, 85, 105),
            .ForeColor = Color.White,
            .FlatStyle = FlatStyle.Flat
        }
        btnOpenFolderInEditor.FlatAppearance.BorderSize = 0
        AddHandler btnOpenFolderInEditor.Click, Sub()
            If Not String.IsNullOrEmpty(txtFilePath.Text) AndAlso File.Exists(txtFilePath.Text) Then
                Process.Start("explorer.exe", "/select,""" & txtFilePath.Text & """")
            Else
                MessageBox.Show("Local file not found at specified path.", "File Not Found")
            End If
        End Sub
        pnlDig.Controls.Add(btnOpenFolderInEditor)

        pnlDig.Controls.Add(New Label() With {.Text = "Cloud / Online Reader URL (Optional):", .Location = New Point(20, 180), .AutoSize = True, .Font = New Font("Segoe UI Semibold", 9.5F, FontStyle.Bold)})
        txtExternalUrl = New TextBox() With {.Location = New Point(20, 204), .Width = 650}
        pnlDig.Controls.Add(txtExternalUrl)

        Dim pnlMetaBox As New Panel() With {
            .Location = New Point(20, 255),
            .Size = New Size(790, 110),
            .BorderStyle = BorderStyle.FixedSingle
        }
        pnlDig.Controls.Add(pnlMetaBox)

        lblLinkStatusVal = New Label() With {.Text = "Link Status: Physical Book", .Location = New Point(15, 14), .AutoSize = True, .Font = New Font("Segoe UI Semibold", 9.5F, FontStyle.Bold)}
        lblFileSizeVal = New Label() With {.Text = "File Size: —", .Location = New Point(15, 44), .AutoSize = True}
        lblFileHashVal = New Label() With {.Text = "SHA-256 Fingerprint: —", .Location = New Point(15, 72), .AutoSize = True, .ForeColor = Color.DimGray}
        pnlMetaBox.Controls.AddRange(New Control() {lblLinkStatusVal, lblFileSizeVal, lblFileHashVal})

        tpDigital.Controls.Add(pnlDig)
        tabCtrl.TabPages.Add(tpDigital)
        
        ' Tab 3: Co-Authors
        tpAuthors = New TabPage("Co-Authors")
        Dim pnlAuthors As New Panel() With {.Dock = DockStyle.Fill, .Padding = New Padding(15)}
        Dim lblCo As New Label() With {.Text = "Co-Authors Text (comma separated):", .Location = New Point(15, 10), .AutoSize = True}
        pnlAuthors.Controls.Add(lblCo)
        txtCoAuthors = New TextBox() With {.Location = New Point(15, 32), .Width = 780}
        pnlAuthors.Controls.Add(txtCoAuthors)
        
        Dim lblOther As New Label() With {.Text = "Additional Authors (Author 2 to 10):", .Location = New Point(15, 70), .AutoSize = True, .Font = New Font("Segoe UI", 9.5F, FontStyle.Bold)}
        pnlAuthors.Controls.Add(lblOther)
        
        Dim glAuthors As New TableLayoutPanel() With {
            .ColumnCount = 4, .RowCount = 5,
            .Location = New Point(15, 100), .Size = New Size(780, 220)
        }
        glAuthors.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 15.0F))
        glAuthors.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 35.0F))
        glAuthors.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 15.0F))
        glAuthors.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 35.0F))
        
        For idx As Integer = 2 To 10
            Dim labelText = "Author " & idx & ":"
            txtAuthors2To10(idx - 2) = New TextBox() With {.Width = 220}
            Dim cellRow = (idx - 2) \ 2
            Dim cellCol = ((idx - 2) Mod 2) * 2
            glAuthors.Controls.Add(New Label() With {.Text = labelText, .Anchor = AnchorStyles.Left, .AutoSize = True}, cellCol, cellRow)
            glAuthors.Controls.Add(txtAuthors2To10(idx - 2), cellCol + 1, cellRow)
        Next
        pnlAuthors.Controls.Add(glAuthors)
        tpAuthors.Controls.Add(pnlAuthors)
        tabCtrl.TabPages.Add(tpAuthors)
        
        ' Tab 4: Tech details
        tpTech = New TabPage("Technical Details")
        Dim glTech As New TableLayoutPanel() With {
            .ColumnCount = 2, .RowCount = 6,
            .Dock = DockStyle.Fill, .Padding = New Padding(15),
            .AutoScroll = True
        }
        glTech.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 25.0F))
        glTech.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 75.0F))
        
        glTech.Controls.Add(New Label() With {.Text = "Language:", .Anchor = AnchorStyles.Left, .AutoSize = True}, 0, 0)
        txtLanguage = New TextBox() With {.Width = 250}
        glTech.Controls.Add(txtLanguage, 1, 0)
        
        glTech.Controls.Add(New Label() With {.Text = "Weight:", .Anchor = AnchorStyles.Left, .AutoSize = True}, 0, 1)
        txtWeight = New TextBox() With {.Width = 250}
        glTech.Controls.Add(txtWeight, 1, 1)
        
        glTech.Controls.Add(New Label() With {.Text = "Dimensions:", .Anchor = AnchorStyles.Left, .AutoSize = True}, 0, 2)
        txtDimensions = New TextBox() With {.Width = 250}
        glTech.Controls.Add(txtDimensions, 1, 2)
        
        glTech.Controls.Add(New Label() With {.Text = "LCCN:", .Anchor = AnchorStyles.Left, .AutoSize = True}, 0, 3)
        txtLCCN = New TextBox() With {.Width = 250}
        glTech.Controls.Add(txtLCCN, 1, 3)
        
        glTech.Controls.Add(New Label() With {.Text = "OCLC:", .Anchor = AnchorStyles.Left, .AutoSize = True}, 0, 4)
        txtOCLC = New TextBox() With {.Width = 250}
        glTech.Controls.Add(txtOCLC, 1, 4)
        
        glTech.Controls.Add(New Label() With {.Text = "Subjects:", .Anchor = AnchorStyles.Top, .AutoSize = True}, 0, 5)
        txtSubjects = New TextBox() With {.Width = 500, .Multiline = True, .Height = 100, .ScrollBars = ScrollBars.Vertical}
        glTech.Controls.Add(txtSubjects, 1, 5)
        
        tpTech.Controls.Add(glTech)
        tabCtrl.TabPages.Add(tpTech)
        
        ' Tab 5: Description & Covers
        tpDescCovers = New TabPage("Description & Covers")
        Dim pnlDescCovers As New Panel() With {.Dock = DockStyle.Fill, .Padding = New Padding(15)}
        
        Dim lblD As New Label() With {.Text = "Description / Summary:", .Location = New Point(15, 10), .AutoSize = True}
        pnlDescCovers.Controls.Add(lblD)
        txtDescription = New TextBox() With {.Location = New Point(15, 32), .Width = 400, .Height = 180, .Multiline = True, .ScrollBars = ScrollBars.Vertical}
        pnlDescCovers.Controls.Add(txtDescription)
        
        Dim lblCov As New Label() With {.Text = "Front Cover URL / Path:", .Location = New Point(15, 230), .AutoSize = True}
        pnlDescCovers.Controls.Add(lblCov)
        txtCoverPath = New TextBox() With {.Location = New Point(15, 252), .Width = 290}
        pnlDescCovers.Controls.Add(txtCoverPath)
        btnBrowseCover = New Button() With {.Text = "Browse...", .Location = New Point(315, 250), .Width = 100, .Height = 26}
        AddHandler btnBrowseCover.Click, Sub() BrowseImage(txtCoverPath, pbCover)
        pnlDescCovers.Controls.Add(btnBrowseCover)
        
        Dim lblBack As New Label() With {.Text = "Back Cover URL / Path:", .Location = New Point(15, 290), .AutoSize = True}
        pnlDescCovers.Controls.Add(lblBack)
        txtBackPath = New TextBox() With {.Location = New Point(15, 312), .Width = 290}
        pnlDescCovers.Controls.Add(txtBackPath)
        btnBrowseBack = New Button() With {.Text = "Browse...", .Location = New Point(315, 310), .Width = 100, .Height = 26}
        AddHandler btnBrowseBack.Click, Sub() BrowseImage(txtBackPath, pbBack)
        pnlDescCovers.Controls.Add(btnBrowseBack)
        
        pbCover = New PictureBox() With {.Location = New Point(440, 20), .Width = 160, .Height = 220, .BorderStyle = BorderStyle.FixedSingle, .SizeMode = PictureBoxSizeMode.Zoom}
        pnlDescCovers.Controls.Add(pbCover)
        Dim lblCoverPrev As New Label() With {.Text = "Front Cover Preview", .Location = New Point(440, 245), .Width = 160, .TextAlign = ContentAlignment.MiddleCenter}
        pnlDescCovers.Controls.Add(lblCoverPrev)
        
        pbBack = New PictureBox() With {.Location = New Point(620, 20), .Width = 160, .Height = 220, .BorderStyle = BorderStyle.FixedSingle, .SizeMode = PictureBoxSizeMode.Zoom}
        pnlDescCovers.Controls.Add(pbBack)
        Dim lblBackPrev As New Label() With {.Text = "Back Cover Preview", .Location = New Point(620, 245), .Width = 160, .TextAlign = ContentAlignment.MiddleCenter}
        pnlDescCovers.Controls.Add(lblBackPrev)
        
        tpDescCovers.Controls.Add(pnlDescCovers)
        tabCtrl.TabPages.Add(tpDescCovers)
        
        ' Tab 6: Scanner / Lookup
        tpLookup = New TabPage("ISBN Scanner / Lookup")
        Dim pnlLookup As New Panel() With {.Dock = DockStyle.Fill, .Padding = New Padding(20)}
        Dim lblScan As New Label() With {.Text = "Enter or Scan ISBN (10 or 13 digits):", .Location = New Point(20, 20), .AutoSize = True, .Font = New Font("Segoe UI", 11, FontStyle.Bold)}
        pnlLookup.Controls.Add(lblScan)
        
        txtScannerInput = New TextBox() With {.Location = New Point(20, 50), .Width = 350, .Font = New Font("Segoe UI", 12)}
        pnlLookup.Controls.Add(txtScannerInput)
        
        btnGoogleLookup = New Button() With {
            .Text = "🔍 Google Books Lookup",
            .Location = New Point(20, 95),
            .Width = 210,
            .Height = 35,
            .BackColor = Color.FromArgb(76, 175, 80),
            .ForeColor = Color.White,
            .FlatStyle = FlatStyle.Flat
        }
        btnGoogleLookup.FlatAppearance.BorderSize = 0
        AddHandler btnGoogleLookup.Click, AddressOf GoogleLookupClick
        pnlLookup.Controls.Add(btnGoogleLookup)
        
        btnGeminiLookup = New Button() With {
            .Text = "🤖 AI Lookup (Gemini)",
            .Location = New Point(240, 95),
            .Width = 210,
            .Height = 35,
            .BackColor = Color.FromArgb(156, 39, 176),
            .ForeColor = Color.White,
            .FlatStyle = FlatStyle.Flat
        }
        btnGeminiLookup.FlatAppearance.BorderSize = 0
        AddHandler btnGeminiLookup.Click, AddressOf GeminiLookupClick
        pnlLookup.Controls.Add(btnGeminiLookup)
        
        lblLookupStatus = New Label() With {
            .Text = "Enter ISBN and choose a lookup service above to pre-fill metadata fields.",
            .Location = New Point(20, 160),
            .Width = 700,
            .Height = 80,
            .ForeColor = Color.DimGray
        }
        pnlLookup.Controls.Add(lblLookupStatus)
        
        tpLookup.Controls.Add(pnlLookup)
        tabCtrl.TabPages.Add(tpLookup)
        
        Dim pnlMain As New Panel() With {.Dock = DockStyle.Fill}
        pnlMain.Controls.Add(tabCtrl)
        Me.Controls.Add(pnlMain)
        
        ' Footer Panel
        Dim pnlFooter As New Panel() With {
            .Dock = DockStyle.Bottom,
            .Height = 50,
            .BackColor = Color.FromArgb(236, 239, 241)
        }
        Me.Controls.Add(pnlFooter)
        
        lblFormStatus = New Label() With {
            .Text = "",
            .Location = New Point(15, 17),
            .AutoSize = True,
            .Font = New Font("Segoe UI", 9.0F, FontStyle.Bold)
        }
        pnlFooter.Controls.Add(lblFormStatus)
        
        btnSave = New Button() With {
            .Text = "💾 Save Changes",
            .Location = New Point(620, 10),
            .Width = 130,
            .Height = 30,
            .BackColor = Color.FromArgb(46, 125, 50),
            .ForeColor = Color.White,
            .FlatStyle = FlatStyle.Flat
        }
        btnSave.FlatAppearance.BorderSize = 0
        AddHandler btnSave.Click, AddressOf btnSave_Click
        pnlFooter.Controls.Add(btnSave)
        
        btnCancel = New Button() With {
            .Text = "Cancel",
            .Location = New Point(760, 10),
            .Width = 80,
            .Height = 30,
            .BackColor = Color.FromArgb(120, 144, 156),
            .ForeColor = Color.White,
            .FlatStyle = FlatStyle.Flat
        }
        btnCancel.FlatAppearance.BorderSize = 0
        AddHandler btnCancel.Click, Sub() Me.Close()
        pnlFooter.Controls.Add(btnCancel)
    End Sub

    Private Sub BrowseDigitalFileClick(sender As Object, e As EventArgs)
        Using ofd As New OpenFileDialog()
            ofd.Title = "Select Local eBook File"
            ofd.Filter = "eBook Files (*.pdf;*.epub;*.mobi;*.azw3;*.djvu)|*.pdf;*.epub;*.mobi;*.azw3;*.djvu|All Files (*.*)|*.*"
            If ofd.ShowDialog() = DialogResult.OK Then
                txtFilePath.Text = ofd.FileName
                Dim ext As String = Path.GetExtension(ofd.FileName).TrimStart("."c).ToUpper()
                If cmbBookFormat.Items.Contains(ext) Then
                    cmbBookFormat.SelectedItem = ext
                End If
                If String.IsNullOrEmpty(txtTitle.Text.Trim()) Then
                    txtTitle.Text = Path.GetFileNameWithoutExtension(ofd.FileName).Replace("_", " ")
                End If
            End If
        End Using
    End Sub

    Private Sub UpdateDigitalFileState(sender As Object, e As EventArgs)
        Dim fp As String = txtFilePath.Text.Trim()
        If String.IsNullOrEmpty(fp) Then
            lblLinkStatusVal.Text = "Link Status: Physical / No Local File"
            lblLinkStatusVal.ForeColor = Color.Gray
            lblFileSizeVal.Text = "File Size: —"
            lblFileHashVal.Text = "SHA-256 Fingerprint: —"
            _currentFileHash = ""
            _currentFileSize = 0
        ElseIf File.Exists(fp) Then
            Dim fi As New FileInfo(fp)
            _currentFileSize = fi.Length
            _currentFileHash = Program.ComputeFastFileHash(fp)
            lblLinkStatusVal.Text = "Link Status: 🟢 Linked (File Exists on PC)"
            lblLinkStatusVal.ForeColor = Color.FromArgb(22, 101, 52)
            lblFileSizeVal.Text = "File Size: " & Program.FormatFileSize(_currentFileSize)
            lblFileHashVal.Text = "SHA-256 Fingerprint: " & _currentFileHash
        Else
            lblLinkStatusVal.Text = "Link Status: 🔴 Broken Link (File Not Found)"
            lblLinkStatusVal.ForeColor = Color.FromArgb(185, 28, 28)
        End If
    End Sub
    
    Private Sub LoadCategories()
        cmbCategory.Items.Clear()
        Try
            Using conn As New OleDbConnection(Program.connString)
                conn.Open()
                Dim cmd As New OleDbCommand("SELECT CatID, CategoryName FROM BookCategories ORDER BY CategoryName", conn)
                Using reader = cmd.ExecuteReader()
                    While reader.Read()
                        cmbCategory.Items.Add(New CategoryItem(Convert.ToInt32(reader("CatID")), reader("CategoryName").ToString()))
                    End While
                End Using
            End Using
        Catch ex As Exception
            MessageBox.Show("Error loading categories: " & ex.Message)
        End Try
    End Sub
    
    Private Sub LoadBookData()
        Try
            Using conn As New OleDbConnection(Program.connString)
                conn.Open()
                Dim cmd As New OleDbCommand("SELECT * FROM Books WHERE ID = ?", conn)
                cmd.Parameters.AddWithValue("?", _bookId)
                Using reader = cmd.ExecuteReader()
                    If reader.Read() Then
                        txtTitle.Text = reader("Title").ToString()
                        txtAuthor.Text = reader("Author").ToString()
                        txtPublisher.Text = reader("Publisher").ToString()
                        txtPubYear.Text = reader("PubYear").ToString()
                        txtPages.Text = reader("Pages").ToString()
                        txtISBN.Text = reader("ISBN").ToString()
                        txtSeries.Text = reader("Series").ToString()
                        txtCopyNum.Text = reader("CopyNum").ToString()
                        txtCoAuthors.Text = reader("CoAuthors").ToString()
                        
                        For i As Integer = 2 To 10
                            Dim fieldName = "Author" & i
                            If reader(fieldName) IsNot DBNull.Value Then
                                txtAuthors2To10(i - 2).Text = reader(fieldName).ToString()
                            End If
                        Next
                        
                        txtLanguage.Text = reader("Language").ToString()
                        txtWeight.Text = reader("Weight").ToString()
                        txtDimensions.Text = reader("Dimensions").ToString()
                        txtLCCN.Text = reader("LCCN").ToString()
                        txtOCLC.Text = reader("OCLC").ToString()
                        txtSubjects.Text = reader("Subjects").ToString()
                        txtDescription.Text = reader("Description").ToString()
                        txtCoverPath.Text = reader("CoverPath").ToString()
                        txtBackPath.Text = reader("BackPath").ToString()

                        Try
                            Dim fmt As String = If(reader("BookFormat") Is DBNull.Value, "Physical", reader("BookFormat").ToString())
                            If cmbBookFormat.Items.Contains(fmt) Then
                                cmbBookFormat.SelectedItem = fmt
                            Else
                                cmbBookFormat.SelectedIndex = 0
                            End If
                            txtFilePath.Text = If(reader("FilePath") Is DBNull.Value, "", reader("FilePath").ToString())
                            txtExternalUrl.Text = If(reader("ExternalUrl") Is DBNull.Value, "", reader("ExternalUrl").ToString())
                            If String.IsNullOrEmpty(txtExternalUrl.Text) AndAlso reader("ReadingUrl") IsNot DBNull.Value Then
                                txtExternalUrl.Text = reader("ReadingUrl").ToString()
                            End If
                        Catch
                        End Try
                        
                        Dim catIdVal = reader("CategoryID")
                        If catIdVal IsNot Nothing AndAlso catIdVal IsNot DBNull.Value Then
                            Dim idToFind = Convert.ToInt32(catIdVal)
                            For Each item As CategoryItem In cmbCategory.Items
                                If item.CatID = idToFind Then
                                    cmbCategory.SelectedItem = item
                                    Exit For
                                End If
                            Next
                        End If
                        
                        If cmbCategory.SelectedIndex = -1 Then
                            Dim genreVal = reader("Genre").ToString()
                            If Not String.IsNullOrEmpty(genreVal) Then
                                cmbCategory.Text = genreVal
                            End If
                        End If
                        
                        lblFormStatus.Text = "Mode: Editing Book ID " & _bookId
                        lblFormStatus.ForeColor = Color.FromArgb(30, 136, 229)
                        
                        Program.LoadImageSafe(pbCover, txtCoverPath.Text)
                        Program.LoadImageSafe(pbBack, txtBackPath.Text)
                    End If
                End Using
            End Using
        Catch ex As Exception
            MessageBox.Show("Error loading book details: " & ex.Message)
        End Try
    End Sub
    
    Private Sub DisableEditing()
        txtTitle.ReadOnly = True
        txtAuthor.ReadOnly = True
        cmbCategory.Enabled = False
        txtPublisher.ReadOnly = True
        txtPubYear.ReadOnly = True
        txtPages.ReadOnly = True
        txtISBN.ReadOnly = True
        txtSeries.ReadOnly = True
        txtCopyNum.ReadOnly = True
        txtCoAuthors.ReadOnly = True
        For i As Integer = 0 To 8
            txtAuthors2To10(i).ReadOnly = True
        Next
        txtLanguage.ReadOnly = True
        txtWeight.ReadOnly = True
        txtDimensions.ReadOnly = True
        txtLCCN.ReadOnly = True
        txtOCLC.ReadOnly = True
        txtSubjects.ReadOnly = True
        txtDescription.ReadOnly = True
        txtCoverPath.ReadOnly = True
        txtBackPath.ReadOnly = True
        btnBrowseCover.Enabled = False
        btnBrowseBack.Enabled = False
        btnGoogleLookup.Enabled = False
        btnGeminiLookup.Enabled = False
        txtScannerInput.ReadOnly = True
        cmbBookFormat.Enabled = False
        txtFilePath.ReadOnly = True
        btnBrowseFile.Enabled = False
        txtExternalUrl.ReadOnly = True
        btnSave.Enabled = False
    End Sub
    
    Private Sub BrowseImage(txtPath As TextBox, pb As PictureBox)
        Using ofd As New OpenFileDialog()
            ofd.Filter = "Image Files (*.jpg;*.jpeg;*.png;*.gif)|*.jpg;*.jpeg;*.png;*.gif|All files (*.*)|*.*"
            If ofd.ShowDialog() = DialogResult.OK Then
                txtPath.Text = ofd.FileName
                Program.LoadImageSafe(pb, ofd.FileName)
            End If
        End Using
    End Sub
    
    Private Sub GoogleLookupClick(sender As Object, e As EventArgs)
        Dim isbn = txtScannerInput.Text.Trim()
        If String.IsNullOrEmpty(isbn) Then
            MessageBox.Show("Please enter an ISBN to lookup first.", "Lookup Hint")
            Return
        End If
        Me.Cursor = Cursors.WaitCursor
        lblLookupStatus.Text = "Performing Google Books API search..."
        lblLookupStatus.ForeColor = Color.Blue
        Try
            Dim title As String = "", author As String = "", publisher As String = "", year As String = ""
            Dim found As Boolean = False
            Dim gUrl As String = "https://www.googleapis.com/books/v1/volumes?q=isbn:" & isbn
            Dim gReq As HttpWebRequest = DirectCast(WebRequest.Create(gUrl), HttpWebRequest)
            gReq.Timeout = 10000
            
            Using gResp As HttpWebResponse = DirectCast(gReq.GetResponse(), HttpWebResponse)
                Using sr As New StreamReader(gResp.GetResponseStream())
                    Dim json As String = sr.ReadToEnd()
                    If json.Contains("""totalItems"": 1") Or json.Contains("""totalItems"": 2") Or json.Contains("""totalItems"":") AndAlso Not json.Contains("""totalItems"": 0") Then
                        title = Regex.Match(json, """title"":\s*""(.*?)""").Groups(1).Value
                        author = Regex.Match(json, """authors"":\s*\[\s*""(.*?)""").Groups(1).Value
                        publisher = Regex.Match(json, """publisher"":\s*""(.*?)""").Groups(1).Value
                        year = Regex.Match(json, """publishedDate"":\s*""(\d{4})").Groups(1).Value
                        found = True
                    End If
                End Using
            End Using
            
            If Not found Then
                lblLookupStatus.Text = "Google Books failed. Trying fallback scraping..."
                Dim url As String = "https://isbnsearch.org/isbn/" & isbn
                Dim html As String = ""
                Dim req As HttpWebRequest = DirectCast(WebRequest.Create(url), HttpWebRequest)
                req.UserAgent = "Mozilla/5.0"
                req.Timeout = 10000
                Using resp As HttpWebResponse = DirectCast(req.GetResponse(), HttpWebResponse)
                    Using sr As New StreamReader(resp.GetResponseStream())
                        html = sr.ReadToEnd()
                    End Using
                End Using
                title = Regex.Match(html, "<h2>(.*?)</h2>").Groups(1).Value
                author = Regex.Match(html, "<b>Author:</b> (.*?)</p>").Groups(1).Value
                publisher = Regex.Match(html, "<b>Publisher:</b> (.*?)</p>").Groups(1).Value
                Dim publishedStr As String = Regex.Match(html, "<b>Published:</b> (.*?)</p>").Groups(1).Value
                year = Regex.Match(publishedStr, "(\d{4})").Groups(1).Value
                If Not String.IsNullOrEmpty(title) Then found = True
            End If
            
            If found Then
                txtTitle.Text = title
                txtAuthor.Text = author
                txtPublisher.Text = publisher
                txtPubYear.Text = year
                txtISBN.Text = isbn
                lblLookupStatus.Text = "Successfully filled basic metadata from ISBN!"
                lblLookupStatus.ForeColor = Color.Green
                tabCtrl.SelectedTab = tpBasic
                MessageBox.Show("Book metadata pre-filled successfully!", "Lookup Complete", MessageBoxButtons.OK, MessageBoxIcon.Information)
            Else
                lblLookupStatus.Text = "ISBN not found on Google Books or ISBNSearch fallback."
                lblLookupStatus.ForeColor = Color.OrangeRed
                MessageBox.Show("No data found for this ISBN.", "Not Found", MessageBoxButtons.OK, MessageBoxIcon.Information)
            End If
        Catch ex As Exception
            lblLookupStatus.Text = "Error during lookup: " & ex.Message
            lblLookupStatus.ForeColor = Color.Red
            MessageBox.Show("Lookup failed: " & ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error)
        Finally
            Me.Cursor = Cursors.Default
        End Try
    End Sub
    
    Private Sub GeminiLookupClick(sender As Object, e As EventArgs)
        Dim isbn = txtScannerInput.Text.Trim()
        If String.IsNullOrEmpty(isbn) Then
            MessageBox.Show("Please enter an ISBN to lookup first.", "Lookup Hint")
            Return
        End If
        
        Dim apiKey As String = ""
        Try
            Using conn As New OleDbConnection(Program.connString)
                conn.Open()
                Dim cmdGet As New OleDbCommand("SELECT SettingValue FROM Settings WHERE KeyName = 'GeminiApiKey'", conn)
                Dim res = cmdGet.ExecuteScalar()
                If res IsNot Nothing AndAlso res IsNot DBNull.Value Then apiKey = res.ToString()
            End Using
        Catch
        End Try
        
        If String.IsNullOrEmpty(apiKey) Then
            Dim keyPrompt = "Enter your Gemini API Key (from aistudio.google.com). It will be saved for future lookups:"
            apiKey = Interaction.InputBox(keyPrompt, "Gemini API Key Required", "")
            If String.IsNullOrEmpty(apiKey) Then Return
            Program.SaveSetting("GeminiApiKey", apiKey)
        End If
        
        Me.Cursor = Cursors.WaitCursor
        lblLookupStatus.Text = "Connecting to Gemini AI..."
        lblLookupStatus.ForeColor = Color.Blue
        Try
            Dim prompt = "You are a strict bibliographic cataloging assistant. The user will provide an ISBN (10 or 13 digits) or market barcode (such as Egyptian barcode starting with 622): '" & isbn & "'. " & _
                         "CRITICAL RULES: " & _
                         "1. DO NOT GUESS, FABRICATE, OR HALLUCINATE ANY BOOK DATA. " & _
                         "2. Do not return famous fallback books just because the barcode prefix matches a country (like 977 or 622 for Egypt). " & _
                         "3. If it starts with 622, it is an Egyptian market/educational publication barcode. If 978/979/977, it is an ISBN. " & _
                         "4. Prefer original script (e.g. Arabic script for Arabic books). " & _
                         "5. If you are not 100% certain of the exact book matching this specific code, you MUST return null for title and author, and set found: false. " & _
                         "Return ONLY a valid JSON object: " & _
                         "{'found': boolean, 'title': string or null, 'author': string or null, 'publisher': string or null, 'publicationYear': string or null, 'language': string or null, 'category': string or null, 'summary': string or null}"
            
            Dim q = Chr(34)
            Dim promptEscaped = prompt.Replace(q, "'")
            Dim candidateModels = New String() {"gemini-3.5-flash-lite", "gemini-3.5-flash", "gemini-3.1-flash-lite", "gemini-3.8-flash"}
            Dim innerJson = ""
            Dim lastError = ""
            
            For Each model In candidateModels
                For Each withSearch In New Boolean() {True, False}
                    Try
                        If withSearch Then
                            lblLookupStatus.Text = "Searching web for ISBN via Gemini (" & model & ")..."
                        Else
                            lblLookupStatus.Text = "Verifying record via Gemini (" & model & ")..."
                        End If
                        Application.DoEvents()
                        
                        Dim endpoint = "https://generativelanguage.googleapis.com/v1beta/models/" & model & ":generateContent?key=" & apiKey
                        Dim jsonBody As String
                        If withSearch Then
                            jsonBody = "{" & q & "contents" & q & ":[{" & q & "parts" & q & ":[{" & q & "text" & q & ":" & q & promptEscaped & q & "}]}]," & _
                                       q & "tools" & q & ":[{" & q & "googleSearch" & q & ":{}}]," & _
                                       q & "generationConfig" & q & ":{" & q & "temperature" & q & ":0.0}}"
                        Else
                            jsonBody = "{" & q & "contents" & q & ":[{" & q & "parts" & q & ":[{" & q & "text" & q & ":" & q & promptEscaped & q & "}]}]," & _
                                       q & "generationConfig" & q & ":{" & q & "temperature" & q & ":0.0}}"
                        End If
                        
                        Dim responseText = ""
                        Dim req As HttpWebRequest = DirectCast(WebRequest.Create(endpoint), HttpWebRequest)
                        req.Method = "POST"
                        req.ContentType = "application/json"
                        req.Timeout = 20000
                        
                        Dim bodyBytes = System.Text.Encoding.UTF8.GetBytes(jsonBody)
                        req.ContentLength = bodyBytes.Length
                        Using stream = req.GetRequestStream()
                            stream.Write(bodyBytes, 0, bodyBytes.Length)
                        End Using
                        
                        Using resp As HttpWebResponse = DirectCast(req.GetResponse(), HttpWebResponse)
                            Using reader As New StreamReader(resp.GetResponseStream(), System.Text.Encoding.UTF8)
                                responseText = reader.ReadToEnd()
                            End Using
                        End Using
                        
                        Dim textMatch = Regex.Match(responseText, """" & "text" & """" & "\s*:\s*""((?:[^""]|\\"")*)""", RegexOptions.Singleline)
                        If textMatch.Success Then
                            innerJson = textMatch.Groups(1).Value
                            innerJson = innerJson.Replace("\n", " ").Replace(Chr(92) & Chr(34), Chr(34)).Replace(Chr(92) & "/", "/")
                            If Not String.IsNullOrEmpty(innerJson) Then
                                Exit For
                            End If
                        End If
                    Catch exWeb As WebException
                        Dim errBody = ""
                        If exWeb.Response IsNot Nothing Then
                            Using errReader As New StreamReader(exWeb.Response.GetResponseStream(), System.Text.Encoding.UTF8)
                                errBody = errReader.ReadToEnd()
                            End Using
                        End If
                        If withSearch AndAlso (exWeb.Message.Contains("(429)") OrElse errBody.ToLower().Contains("quota")) Then
                            Continue For
                        End If
                        lastError = If(Not String.IsNullOrEmpty(errBody), errBody, exWeb.Message)
                        Exit For
                    Catch exModel As Exception
                        lastError = exModel.Message
                        Exit For
                    End Try
                Next
                If Not String.IsNullOrEmpty(innerJson) Then Exit For
            Next
            
            If String.IsNullOrEmpty(innerJson) Then
                lblLookupStatus.Text = "Gemini failed to resolve. " & lastError
                lblLookupStatus.ForeColor = Color.OrangeRed
                MessageBox.Show("Gemini AI lookup did not yield book metadata: " & lastError, "AI Lookup Failed")
                Return
            End If
            
            Dim isFound = innerJson.ToLower().Contains("""found"": true") OrElse innerJson.ToLower().Contains("""found"":true")
            Dim titleExtracted = Program.GeminiExtractField(innerJson, "title")
            
            If (Not isFound) OrElse String.IsNullOrEmpty(titleExtracted) OrElse titleExtracted = "null" Then
                lblLookupStatus.Text = "لم يتم العثور على بيانات مؤكدة لهذا الرقم"
                lblLookupStatus.ForeColor = Color.DarkOrange
                MessageBox.Show("لم يتم العثور على بيانات مؤكدة لهذا الرقم، يرجى إدخال البيانات يدوياً أو مسح الغلاف", "تنبيه التحقق من الكتاب", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                Return
            End If
            
            txtTitle.Text = titleExtracted
            txtAuthor.Text = Program.GeminiExtractField(innerJson, "author")
            txtPublisher.Text = Program.GeminiExtractField(innerJson, "publisher")
            Dim pubY = Program.GeminiExtractField(innerJson, "publicationYear")
            If String.IsNullOrEmpty(pubY) OrElse pubY = "null" Then pubY = Program.GeminiExtractField(innerJson, "year")
            txtPubYear.Text = If(pubY <> "null", pubY, "")
            Dim langVal = Program.GeminiExtractField(innerJson, "language")
            txtLanguage.Text = If(langVal <> "null", langVal, "Arabic")
            Dim catVal = Program.GeminiExtractField(innerJson, "category")
            If String.IsNullOrEmpty(catVal) OrElse catVal = "null" Then catVal = Program.GeminiExtractField(innerJson, "subjects")
            txtSubjects.Text = If(catVal <> "null", catVal, "")
            Dim sumVal = Program.GeminiExtractField(innerJson, "summary")
            If String.IsNullOrEmpty(sumVal) OrElse sumVal = "null" Then sumVal = Program.GeminiExtractField(innerJson, "description")
            txtDescription.Text = If(sumVal <> "null", sumVal, "")
            txtISBN.Text = isbn
            
            lblLookupStatus.Text = "Successfully verified book metadata using Gemini AI!"
            lblLookupStatus.ForeColor = Color.Green
            tabCtrl.SelectedTab = tpBasic
            MessageBox.Show("تم التحقق بنجاح وتعبئة بيانات الكتاب بواسطة الذكاء الاصطناعي!", "نجاح التحقق", MessageBoxButtons.OK, MessageBoxIcon.Information)

        Catch ex As Exception
            Dim msg = "Gemini API error: " & ex.Message
            If ex.Message.Contains("(429)") Then
                msg = "AI Rate Limit Reached (Error 429). Please wait a minute before trying again."
            End If
            lblLookupStatus.Text = "AI Lookup Failed: " & ex.Message
            lblLookupStatus.ForeColor = Color.Red
            MessageBox.Show(msg, "AI Lookup Error", MessageBoxButtons.OK, MessageBoxIcon.Error)
        Finally
            Me.Cursor = Cursors.Default
        End Try
    End Sub
    
    Private Sub btnSave_Click(sender As Object, e As EventArgs)
        Dim titleStr = txtTitle.Text.Trim()
        Dim authorStr = txtAuthor.Text.Trim()
        
        If String.IsNullOrEmpty(titleStr) OrElse String.IsNullOrEmpty(authorStr) Then
            MessageBox.Show("Title and Primary Author are required fields.", "Input Validation", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return
        End If
        
        Dim genreStr As String = cmbCategory.Text.Trim()
        
        Dim pagesVal As Object = DBNull.Value
        Dim pubYearVal As Object = DBNull.Value
        Dim copyNumVal As Object = DBNull.Value
        
        Dim tempPages As Integer
        If Integer.TryParse(txtPages.Text.Trim(), tempPages) Then pagesVal = tempPages
        Dim tempYear As Integer
        If Integer.TryParse(txtPubYear.Text.Trim(), tempYear) Then pubYearVal = tempYear
        Dim tempCopy As Integer
        If Integer.TryParse(txtCopyNum.Text.Trim(), tempCopy) Then copyNumVal = tempCopy
        
        Dim localCoverPath = txtCoverPath.Text.Trim()
        Dim localBackPath = txtBackPath.Text.Trim()
        Dim isbnStr = txtISBN.Text.Trim()
        
        If localCoverPath.StartsWith("http") Then
            localCoverPath = Program.EnsureLocalImage(_bookId, localCoverPath, "cover")
        End If
        If localBackPath.StartsWith("http") Then
            localBackPath = Program.EnsureLocalImage(_bookId, localBackPath, "back")
        End If

        Dim bookFormatStr As String = If(cmbBookFormat.SelectedItem IsNot Nothing, cmbBookFormat.SelectedItem.ToString(), "Physical")
        Dim filePathStr As String = txtFilePath.Text.Trim()
        Dim externalUrlStr As String = txtExternalUrl.Text.Trim()
        Dim isEbookBit As Boolean = (bookFormatStr <> "Physical" OrElse Not String.IsNullOrEmpty(filePathStr) OrElse Not String.IsNullOrEmpty(externalUrlStr))
        Dim linkStatusStr As String = "Physical"
        If Not String.IsNullOrEmpty(filePathStr) Then
            linkStatusStr = If(File.Exists(filePathStr), "Linked", "Broken Link")
        ElseIf Not String.IsNullOrEmpty(externalUrlStr) Then
            linkStatusStr = "CloudOnly"
        End If
        
        Try
            Using conn As New OleDbConnection(Program.connString)
                conn.Open()
                Dim catIdVal As Object = Program.EnsureCategoryId(conn, genreStr)

                If _bookId = 0 Then
                    Dim sql = "INSERT INTO Books (Title, Author, Author2, Author3, Author4, Author5, Author6, Author7, Author8, Author9, Author10, CoAuthors, Pages, PubYear, Publisher, ISBN, CopyNum, Series, CoverPath, BackPath, Genre, Description, Language, Weight, Dimensions, LCCN, OCLC, Subjects, AddedBy, CategoryID, LibraryName, BookFormat, FilePath, FileHash, FileSizeBytes, LinkStatus, ExternalUrl, ReadingUrl, IsEBook) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)"
                    Using cmd As New OleDbCommand(sql, conn)
                        cmd.Parameters.AddWithValue("?", titleStr)
                        cmd.Parameters.AddWithValue("?", authorStr)
                        For i As Integer = 2 To 10
                            cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(txtAuthors2To10(i - 2).Text), DBNull.Value, txtAuthors2To10(i - 2).Text.Trim()))
                        Next
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(txtCoAuthors.Text), DBNull.Value, txtCoAuthors.Text.Trim()))
                        cmd.Parameters.AddWithValue("?", pagesVal)
                        cmd.Parameters.AddWithValue("?", pubYearVal)
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(txtPublisher.Text), DBNull.Value, txtPublisher.Text.Trim()))
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(isbnStr), DBNull.Value, isbnStr))
                        cmd.Parameters.AddWithValue("?", copyNumVal)
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(txtSeries.Text), DBNull.Value, txtSeries.Text.Trim()))
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(localCoverPath), DBNull.Value, localCoverPath))
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(localBackPath), DBNull.Value, localBackPath))
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(genreStr), DBNull.Value, genreStr))
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(txtDescription.Text), DBNull.Value, txtDescription.Text.Trim()))
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(txtLanguage.Text), DBNull.Value, txtLanguage.Text.Trim()))
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(txtWeight.Text), DBNull.Value, txtWeight.Text.Trim()))
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(txtDimensions.Text), DBNull.Value, txtDimensions.Text.Trim()))
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(txtLCCN.Text), DBNull.Value, txtLCCN.Text.Trim()))
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(txtOCLC.Text), DBNull.Value, txtOCLC.Text.Trim()))
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(txtSubjects.Text), DBNull.Value, txtSubjects.Text.Trim()))
                        cmd.Parameters.AddWithValue("?", Program.SessionUser)
                        cmd.Parameters.AddWithValue("?", catIdVal)
                        cmd.Parameters.AddWithValue("?", Program.currentLibrary)
                        cmd.Parameters.AddWithValue("?", bookFormatStr)
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(filePathStr), DBNull.Value, filePathStr))
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(_currentFileHash), DBNull.Value, _currentFileHash))
                        cmd.Parameters.AddWithValue("?", CInt(Math.Min(_currentFileSize, Integer.MaxValue)))
                        cmd.Parameters.AddWithValue("?", linkStatusStr)
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(externalUrlStr), DBNull.Value, externalUrlStr))
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(externalUrlStr), DBNull.Value, externalUrlStr))
                        cmd.Parameters.AddWithValue("?", isEbookBit)
                        cmd.ExecuteNonQuery()
                    End Using
                    Program.SyncBookToSupabaseAsync(titleStr, authorStr, genreStr, isbnStr, Program.currentLibrary, bookFormatStr, filePathStr, _currentFileHash, _currentFileSize, linkStatusStr, externalUrlStr, txtCoverPath.Text.Trim())
                    MessageBox.Show("New book successfully added!", "Added Successfully", MessageBoxButtons.OK, MessageBoxIcon.Information)
                Else
                    Dim sql = "UPDATE Books SET Title=?, Author=?, Author2=?, Author3=?, Author4=?, Author5=?, Author6=?, Author7=?, Author8=?, Author9=?, Author10=?, CoAuthors=?, Pages=?, PubYear=?, Publisher=?, ISBN=?, CopyNum=?, Series=?, CoverPath=?, BackPath=?, Genre=?, Description=?, Language=?, Weight=?, Dimensions=?, LCCN=?, OCLC=?, Subjects=?, EditedBy=?, CategoryID=?, BookFormat=?, FilePath=?, FileHash=?, FileSizeBytes=?, LinkStatus=?, ExternalUrl=?, ReadingUrl=?, IsEBook=? WHERE ID=?"
                    Using cmd As New OleDbCommand(sql, conn)
                        cmd.Parameters.AddWithValue("?", titleStr)
                        cmd.Parameters.AddWithValue("?", authorStr)
                        For i As Integer = 2 To 10
                            cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(txtAuthors2To10(i - 2).Text), DBNull.Value, txtAuthors2To10(i - 2).Text.Trim()))
                        Next
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(txtCoAuthors.Text), DBNull.Value, txtCoAuthors.Text.Trim()))
                        cmd.Parameters.AddWithValue("?", pagesVal)
                        cmd.Parameters.AddWithValue("?", pubYearVal)
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(txtPublisher.Text), DBNull.Value, txtPublisher.Text.Trim()))
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(isbnStr), DBNull.Value, isbnStr))
                        cmd.Parameters.AddWithValue("?", copyNumVal)
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(txtSeries.Text), DBNull.Value, txtSeries.Text.Trim()))
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(localCoverPath), DBNull.Value, localCoverPath))
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(localBackPath), DBNull.Value, localBackPath))
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(genreStr), DBNull.Value, genreStr))
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(txtDescription.Text), DBNull.Value, txtDescription.Text.Trim()))
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(txtLanguage.Text), DBNull.Value, txtLanguage.Text.Trim()))
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(txtWeight.Text), DBNull.Value, txtWeight.Text.Trim()))
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(txtDimensions.Text), DBNull.Value, txtDimensions.Text.Trim()))
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(txtLCCN.Text), DBNull.Value, txtLCCN.Text.Trim()))
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(txtOCLC.Text), DBNull.Value, txtOCLC.Text.Trim()))
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(txtSubjects.Text), DBNull.Value, txtSubjects.Text.Trim()))
                        cmd.Parameters.AddWithValue("?", Program.SessionUser)
                        cmd.Parameters.AddWithValue("?", catIdVal)
                        cmd.Parameters.AddWithValue("?", bookFormatStr)
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(filePathStr), DBNull.Value, filePathStr))
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(_currentFileHash), DBNull.Value, _currentFileHash))
                        cmd.Parameters.AddWithValue("?", CInt(Math.Min(_currentFileSize, Integer.MaxValue)))
                        cmd.Parameters.AddWithValue("?", linkStatusStr)
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(externalUrlStr), DBNull.Value, externalUrlStr))
                        cmd.Parameters.AddWithValue("?", If(String.IsNullOrEmpty(externalUrlStr), DBNull.Value, externalUrlStr))
                        cmd.Parameters.AddWithValue("?", isEbookBit)
                        cmd.Parameters.AddWithValue("?", _bookId)
                        cmd.ExecuteNonQuery()
                    End Using
                    MessageBox.Show("Book details successfully updated!", "Saved Successfully", MessageBoxButtons.OK, MessageBoxIcon.Information)
                End If
                
                Me.DialogResult = DialogResult.OK
                Me.Close()
            End Using
        Catch ex As Exception
            MessageBox.Show("Failed to save book data: " & ex.Message, "Error Saving", MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub
End Class
' ======================================================================
' CLASS: LibraryManagerForm
' Description: Dialog to manage database libraries (CRUD + Merge).
' ======================================================================
Public Class LibraryManagerForm
    Inherits Form
    Private lstLibraries As ListBox
    Private btnAddLib As Button
    Private btnRenameLib As Button
    Private btnDeleteLib As Button
    Private btnMergeLib As Button
    Private btnClose As Button
    
    Public Sub New()
        InitializeComponent()
        LoadLibraries()
        If Program.IsLocked Then
            btnAddLib.Enabled = False
            btnRenameLib.Enabled = False
            btnDeleteLib.Enabled = False
            btnMergeLib.Enabled = False
        End If
        ThemeManager.ApplyTheme(Me)
    End Sub
    
    Private Sub InitializeComponent()
        Me.Text = "Manage Libraries"
        Me.Size = New Size(520, 380)
        Me.StartPosition = FormStartPosition.CenterParent
        Me.FormBorderStyle = FormBorderStyle.FixedDialog
        Me.MaximizeBox = False
        Me.MinimizeBox = False
        Me.Font = New Font("Segoe UI", Program.BaseFontSize)
        
        Dim lblTitle As New Label() With {
            .Text = "System Libraries",
            .Location = New Point(15, 15),
            .Font = New Font("Segoe UI", 12, FontStyle.Bold),
            .AutoSize = True
        }
        Me.Controls.Add(lblTitle)
        
        lstLibraries = New ListBox() With {
            .Location = New Point(15, 45),
            .Width = 320,
            .Height = 270,
            .BorderStyle = BorderStyle.FixedSingle
        }
        Me.Controls.Add(lstLibraries)
        
        Dim xOffset = 350
        Dim yStart = 45
        Dim btnHeight = 35
        Dim btnWidth = 140
        
        btnAddLib = New Button() With {
            .Text = "➕ Add Library",
            .Location = New Point(xOffset, yStart),
            .Width = btnWidth, .Height = btnHeight,
            .BackColor = Color.FromArgb(46, 125, 50),
            .ForeColor = Color.White,
            .FlatStyle = FlatStyle.Flat
        }
        btnAddLib.FlatAppearance.BorderSize = 0
        AddHandler btnAddLib.Click, AddressOf AddLibraryClick
        Me.Controls.Add(btnAddLib)
        
        btnRenameLib = New Button() With {
            .Text = "✏ Rename",
            .Location = New Point(xOffset, yStart + 45),
            .Width = btnWidth, .Height = btnHeight,
            .BackColor = Color.FromArgb(30, 136, 229),
            .ForeColor = Color.White,
            .FlatStyle = FlatStyle.Flat
        }
        btnRenameLib.FlatAppearance.BorderSize = 0
        AddHandler btnRenameLib.Click, AddressOf RenameLibraryClick
        Me.Controls.Add(btnRenameLib)
        
        btnDeleteLib = New Button() With {
            .Text = "✖ Delete",
            .Location = New Point(xOffset, yStart + 90),
            .Width = btnWidth, .Height = btnHeight,
            .BackColor = Color.FromArgb(198, 40, 40),
            .ForeColor = Color.White,
            .FlatStyle = FlatStyle.Flat
        }
        btnDeleteLib.FlatAppearance.BorderSize = 0
        AddHandler btnDeleteLib.Click, AddressOf DeleteLibraryClick
        Me.Controls.Add(btnDeleteLib)
        
        btnMergeLib = New Button() With {
            .Text = "🔗 Merge Libraries",
            .Location = New Point(xOffset, yStart + 135),
            .Width = btnWidth, .Height = btnHeight,
            .BackColor = Color.FromArgb(141, 110, 99),
            .ForeColor = Color.White,
            .FlatStyle = FlatStyle.Flat
        }
        btnMergeLib.FlatAppearance.BorderSize = 0
        AddHandler btnMergeLib.Click, AddressOf MergeLibraryClick
        Me.Controls.Add(btnMergeLib)
        
        btnClose = New Button() With {
            .Text = "Close",
            .Location = New Point(xOffset, yStart + 235),
            .Width = btnWidth, .Height = btnHeight,
            .BackColor = Color.FromArgb(120, 144, 156),
            .ForeColor = Color.White,
            .FlatStyle = FlatStyle.Flat
        }
        btnClose.FlatAppearance.BorderSize = 0
        AddHandler btnClose.Click, Sub() Me.Close()
        Me.Controls.Add(btnClose)
    End Sub
    
    Private Sub LoadLibraries()
        lstLibraries.Items.Clear()
        Try
            Using conn As New OleDbConnection(Program.connString)
                conn.Open()
                Dim cmd As New OleDbCommand("SELECT LibName FROM Libraries ORDER BY LibName", conn)
                Using reader = cmd.ExecuteReader()
                    While reader.Read()
                        lstLibraries.Items.Add(reader("LibName").ToString())
                    End While
                End Using
            End Using
        Catch ex As Exception
            MessageBox.Show("Error loading libraries: " & ex.Message)
        End Try
    End Sub
    
    Private Sub AddLibraryClick(sender As Object, e As EventArgs)
        Dim libName = Interaction.InputBox("Enter name for the new library:", "Create Library", "").Trim()
        If String.IsNullOrEmpty(libName) Then Return
        
        Try
            Using conn As New OleDbConnection(Program.connString)
                conn.Open()
                Dim cmd As New OleDbCommand("INSERT INTO Libraries (LibName) VALUES (?)", conn)
                cmd.Parameters.AddWithValue("?", libName)
                cmd.ExecuteNonQuery()
            End Using
            LoadLibraries()
            MessageBox.Show("Library created successfully!", "Success")
        Catch ex As Exception
            MessageBox.Show("Error creating library: " & ex.Message, "Error")
        End Try
    End Sub
    
    Private Sub RenameLibraryClick(sender As Object, e As EventArgs)
        If lstLibraries.SelectedItem Is Nothing Then
            MessageBox.Show("Please select a library to rename.", "Selection Required")
            Return
        End If
        
        Dim oldName = lstLibraries.SelectedItem.ToString()
        Dim newName = Interaction.InputBox("Enter new name for the library '" & oldName & "':", "Rename Library", oldName).Trim()
        If String.IsNullOrEmpty(newName) OrElse newName = oldName Then Return
        
        Try
            Using conn As New OleDbConnection(Program.connString)
                conn.Open()
                Try
                    Dim cmdI As New OleDbCommand("INSERT INTO Libraries (LibName) VALUES (?)", conn)
                    cmdI.Parameters.AddWithValue("?", newName)
                    cmdI.ExecuteNonQuery()
                Catch ex As Exception
                    MessageBox.Show("A library with that name already exists.", "Naming Collision")
                    Return
                End Try
                
                Dim cmdU As New OleDbCommand("UPDATE Books SET LibraryName = ? WHERE LibraryName = ?", conn)
                cmdU.Parameters.AddWithValue("?", newName)
                cmdU.Parameters.AddWithValue("?", oldName)
                cmdU.ExecuteNonQuery()
                
                Dim cmdD As New OleDbCommand("DELETE FROM Libraries WHERE LibName = ?", conn)
                cmdD.Parameters.AddWithValue("?", oldName)
                cmdD.ExecuteNonQuery()
                
                If Program.currentLibrary = oldName Then
                    Program.currentLibrary = newName
                End If
            End Using
            LoadLibraries()
            MessageBox.Show("Library renamed successfully!", "Success")
        Catch ex As Exception
            MessageBox.Show("Error renaming library: " & ex.Message, "Error")
        End Try
    End Sub
    
    Private Sub DeleteLibraryClick(sender As Object, e As EventArgs)
        If lstLibraries.SelectedItem Is Nothing Then
            MessageBox.Show("Please select a library to delete.", "Selection Required")
            Return
        End If
        
        Dim selectedLib = lstLibraries.SelectedItem.ToString()
        
        If lstLibraries.Items.Count <= 1 Then
            MessageBox.Show("Cannot delete the only remaining library in the database.", "Operation Cancelled")
            Return
        End If
        
        Dim msg = String.Format("Are you sure you want to delete the library '{0}' and ALL of the books in it? This is irreversible!", selectedLib)
        Dim res = MessageBox.Show(msg, "Verify Deletion", MessageBoxButtons.YesNo, MessageBoxIcon.Warning)
        If res <> DialogResult.Yes Then Return
        
        Try
            Using conn As New OleDbConnection(Program.connString)
                conn.Open()
                Dim cmdB As New OleDbCommand("DELETE FROM Books WHERE LibraryName = ?", conn)
                cmdB.Parameters.AddWithValue("?", selectedLib)
                cmdB.ExecuteNonQuery()
                
                Dim cmdL As New OleDbCommand("DELETE FROM Libraries WHERE LibName = ?", conn)
                cmdL.Parameters.AddWithValue("?", selectedLib)
                cmdL.ExecuteNonQuery()
                
                If Program.currentLibrary = selectedLib Then
                    For Each item In lstLibraries.Items
                        If item.ToString() <> selectedLib Then
                            Program.currentLibrary = item.ToString()
                            Exit For
                        End If
                    Next
                End If
            End Using
            LoadLibraries()
            MessageBox.Show("Library and its collection deleted.", "Complete")
        Catch ex As Exception
            MessageBox.Show("Error deleting library: " & ex.Message)
        End Try
    End Sub
    
    Private Sub MergeLibraryClick(sender As Object, e As EventArgs)
        If lstLibraries.SelectedItem Is Nothing Then
            MessageBox.Show("Please select the source library to merge.", "Selection Required")
            Return
        End If
        
        Dim sourceLib = lstLibraries.SelectedItem.ToString()
        Dim targetLib = Interaction.InputBox("Enter the exact name of the destination library to merge books into:", "Merge Libraries", "").Trim()
        If String.IsNullOrEmpty(targetLib) OrElse targetLib = sourceLib Then Return
        
        Dim targetExists = False
        For Each item In lstLibraries.Items
            If item.ToString().Equals(targetLib, StringComparison.OrdinalIgnoreCase) Then
                targetExists = True
                Exit For
            End If
        Next
        
        If Not targetExists Then
            MessageBox.Show("Destination library does not exist.", "Invalid Destination")
            Return
        End If
        
        Dim msg = String.Format("Merge books from '{0}' into '{1}'? The library '{0}' will be removed afterwards.", sourceLib, targetLib)
        If MessageBox.Show(msg, "Confirm Merge", MessageBoxButtons.YesNo, MessageBoxIcon.Question) = DialogResult.Yes Then
            Try
                Using conn As New OleDbConnection(Program.connString)
                    conn.Open()
                    Dim cmdU As New OleDbCommand("UPDATE Books SET LibraryName = ? WHERE LibraryName = ?", conn)
                    cmdU.Parameters.AddWithValue("?", targetLib)
                    cmdU.Parameters.AddWithValue("?", sourceLib)
                    cmdU.ExecuteNonQuery()
                    
                    Dim cmdD As New OleDbCommand("DELETE FROM Libraries WHERE LibName = ?", conn)
                    cmdD.Parameters.AddWithValue("?", sourceLib)
                    cmdD.ExecuteNonQuery()
                    
                    If Program.currentLibrary = sourceLib Then
                        Program.currentLibrary = targetLib
                    End If
                End Using
                LoadLibraries()
                MessageBox.Show("Libraries merged successfully!", "Success")
            Catch ex As Exception
                MessageBox.Show("Merge failed: " & ex.Message)
            End Try
        End If
    End Sub
End Class

' ======================================================================
' CLASS: SettingsForm
' Description: System configurations (Database, UI scaling, HTTP Server, Users).
' ======================================================================
Public Class SettingsForm
    Inherits Form
    Private tabCtrl As TabControl
    Private tpDb As TabPage
    Private tpStyle As TabPage
    Private tpTools As TabPage
    Private tpUsers As TabPage
    
    ' DB Controls
    Private txtConnString As TextBox
    Private btnTestConn As Button
    Private btnSaveDb As Button
    
    ' Style Controls
    Private cmbTheme As ComboBox
    Private cmbFontSize As ComboBox
    Private btnSaveStyle As Button
    
    ' Tools Controls
    Private chkWebServer As CheckBox
    Private btnHarvester As Button
    Private btnExportCsv As Button
    
    ' Users Controls
    Private lstUsers As ListBox
    Private btnAddUser As Button
    Private btnDelUser As Button
    Private btnChangePass As Button

    Public Sub New()
        InitializeComponent()
        LoadSettings()
        ThemeManager.ApplyTheme(Me)
    End Sub
    
    Private Sub InitializeComponent()
        Me.Text = "System Configuration & Tools"
        Me.Size = New Size(580, 430)
        Me.StartPosition = FormStartPosition.CenterParent
        Me.FormBorderStyle = FormBorderStyle.FixedDialog
        Me.MaximizeBox = False
        Me.MinimizeBox = False
        Me.Font = New Font("Segoe UI", Program.BaseFontSize)
        
        tabCtrl = New TabControl() With {.Dock = DockStyle.Fill}
        
        ' Tab 1: Database
        tpDb = New TabPage("Database Settings")
        Dim pnlDb As New Panel() With {.Dock = DockStyle.Fill, .Padding = New Padding(20)}
        Dim lblConn As New Label() With {.Text = "Database Connection String:", .Location = New Point(20, 20), .AutoSize = True}
        pnlDb.Controls.Add(lblConn)
        txtConnString = New TextBox() With {.Location = New Point(20, 42), .Width = 510, .Height = 120, .Multiline = True, .ScrollBars = ScrollBars.Vertical}
        pnlDb.Controls.Add(txtConnString)
        
        btnTestConn = New Button() With {
            .Text = "⚡ Test Connection",
            .Location = New Point(20, 180),
            .Width = 150, .Height = 32,
            .BackColor = Color.FromArgb(120, 144, 156),
            .ForeColor = Color.White,
            .FlatStyle = FlatStyle.Flat
        }
        btnTestConn.FlatAppearance.BorderSize = 0
        AddHandler btnTestConn.Click, AddressOf TestConnectionClick
        pnlDb.Controls.Add(btnTestConn)
        
        btnSaveDb = New Button() With {
            .Text = "💾 Save DB Settings",
            .Location = New Point(180, 180),
            .Width = 160, .Height = 32,
            .BackColor = Color.FromArgb(46, 125, 50),
            .ForeColor = Color.White,
            .FlatStyle = FlatStyle.Flat
        }
        btnSaveDb.FlatAppearance.BorderSize = 0
        AddHandler btnSaveDb.Click, AddressOf SaveDbClick
        pnlDb.Controls.Add(btnSaveDb)
        
        Dim lblDbNote As New Label() With {
            .Text = "Note: Changes to the database settings will require the application to be restarted.",
            .Location = New Point(20, 230), .Width = 510, .Height = 50, .ForeColor = Color.DimGray
        }
        pnlDb.Controls.Add(lblDbNote)
        tpDb.Controls.Add(pnlDb)
        tabCtrl.TabPages.Add(tpDb)
        
        ' Tab 2: Style
        tpStyle = New TabPage("Appearance Settings")
        Dim pnlStyle As New Panel() With {.Dock = DockStyle.Fill, .Padding = New Padding(20)}
        
        Dim lblTheme As New Label() With {.Text = "Visual Theme Style:", .Location = New Point(20, 20), .AutoSize = True}
        pnlStyle.Controls.Add(lblTheme)
        cmbTheme = New ComboBox() With {.Location = New Point(20, 42), .Width = 200, .DropDownStyle = ComboBoxStyle.DropDownList}
        cmbTheme.Items.AddRange(New String() {"Light Ivory", "Dark Slate"})
        pnlStyle.Controls.Add(cmbTheme)
        
        Dim lblSize As New Label() With {.Text = "User Interface Scale (Font Size):", .Location = New Point(20, 90), .AutoSize = True}
        pnlStyle.Controls.Add(lblSize)
        cmbFontSize = New ComboBox() With {.Location = New Point(20, 112), .Width = 100, .DropDownStyle = ComboBoxStyle.DropDownList}
        cmbFontSize.Items.AddRange(New String() {"8", "9", "10", "11", "12", "14", "16"})
        pnlStyle.Controls.Add(cmbFontSize)
        
        btnSaveStyle = New Button() With {
            .Text = "💾 Apply Appearance",
            .Location = New Point(20, 180),
            .Width = 180, .Height = 32,
            .BackColor = Color.FromArgb(46, 125, 50),
            .ForeColor = Color.White,
            .FlatStyle = FlatStyle.Flat
        }
        btnSaveStyle.FlatAppearance.BorderSize = 0
        AddHandler btnSaveStyle.Click, AddressOf SaveStyleClick
        pnlStyle.Controls.Add(btnSaveStyle)
        tpStyle.Controls.Add(pnlStyle)
        tabCtrl.TabPages.Add(tpStyle)
        
        ' Tab 3: Tools & HTTP
        tpTools = New TabPage("System Tools")
        Dim pnlTools As New Panel() With {.Dock = DockStyle.Fill, .Padding = New Padding(20)}
        
        chkWebServer = New CheckBox() With {
            .Text = "Enable HTTP Dashboard (Port 8080)",
            .Location = New Point(20, 20),
            .Width = 450, .Height = 30
        }
        AddHandler chkWebServer.CheckedChanged, AddressOf WebServerCheckChanged
        pnlTools.Controls.Add(chkWebServer)
        
        btnHarvester = New Button() With {
            .Text = "🖼 Image Harvester (Download all web URLs to local)",
            .Location = New Point(20, 70),
            .Width = 400, .Height = 35,
            .BackColor = Color.FromArgb(141, 110, 99),
            .ForeColor = Color.White,
            .FlatStyle = FlatStyle.Flat
        }
        btnHarvester.FlatAppearance.BorderSize = 0
        AddHandler btnHarvester.Click, AddressOf ImageHarvesterClick
        pnlTools.Controls.Add(btnHarvester)
        
        btnExportCsv = New Button() With {
            .Text = "📊 Export Current Library to CSV Report",
            .Location = New Point(20, 120),
            .Width = 400, .Height = 35,
            .BackColor = Color.FromArgb(84, 110, 122),
            .ForeColor = Color.White,
            .FlatStyle = FlatStyle.Flat
        }
        btnExportCsv.FlatAppearance.BorderSize = 0
        AddHandler btnExportCsv.Click, Sub() Program.ExportBooksToCsv(Program.currentLibrary)
        pnlTools.Controls.Add(btnExportCsv)
        
        tpTools.Controls.Add(pnlTools)
        tabCtrl.TabPages.Add(tpTools)
        
        ' Tab 4: User Provisioning
        tpUsers = New TabPage("User Provisioning")
        Dim pnlUsers As New Panel() With {.Dock = DockStyle.Fill, .Padding = New Padding(15)}
        
        lstUsers = New ListBox() With {
            .Location = New Point(15, 15),
            .Width = 320, .Height = 300,
            .BorderStyle = BorderStyle.FixedSingle
        }
        pnlUsers.Controls.Add(lstUsers)
        
        Dim uxOffset = 350
        Dim uyStart = 15
        Dim ubtnHeight = 32
        Dim ubtnWidth = 150
        
        btnAddUser = New Button() With {
            .Text = "👤 Add Account",
            .Location = New Point(uxOffset, uyStart),
            .Width = ubtnWidth, .Height = ubtnHeight,
            .BackColor = Color.FromArgb(46, 125, 50),
            .ForeColor = Color.White,
            .FlatStyle = FlatStyle.Flat
        }
        btnAddUser.FlatAppearance.BorderSize = 0
        AddHandler btnAddUser.Click, AddressOf AddUserClick
        pnlUsers.Controls.Add(btnAddUser)
        
        btnChangePass = New Button() With {
            .Text = "🔑 New Password",
            .Location = New Point(uxOffset, uyStart + 40),
            .Width = ubtnWidth, .Height = ubtnHeight,
            .BackColor = Color.FromArgb(30, 136, 229),
            .ForeColor = Color.White,
            .FlatStyle = FlatStyle.Flat
        }
        btnChangePass.FlatAppearance.BorderSize = 0
        AddHandler btnChangePass.Click, AddressOf ChangePassClick
        pnlUsers.Controls.Add(btnChangePass)
        
        btnDelUser = New Button() With {
            .Text = "✖ Remove Account",
            .Location = New Point(uxOffset, uyStart + 80),
            .Width = ubtnWidth, .Height = ubtnHeight,
            .BackColor = Color.FromArgb(198, 40, 40),
            .ForeColor = Color.White,
            .FlatStyle = FlatStyle.Flat
        }
        btnDelUser.FlatAppearance.BorderSize = 0
        AddHandler btnDelUser.Click, AddressOf RemoveUserClick
        pnlUsers.Controls.Add(btnDelUser)
        
        tpUsers.Controls.Add(pnlUsers)
        
        If Program.SessionRole = "SuperAdmin" Then
            tabCtrl.TabPages.Add(tpUsers)
            LoadUsers()
        End If
        
        Me.Controls.Add(tabCtrl)
    End Sub
    
    Private Sub LoadSettings()
        txtConnString.Text = Program.connString
        cmbTheme.SelectedItem = ThemeManager.CurrentTheme
        cmbFontSize.SelectedItem = Convert.ToInt32(Program.BaseFontSize).ToString()
        chkWebServer.Checked = (Program.GetSetting("WebServerEnabled", "True") = "True")
    End Sub
    
    Private Sub TestConnectionClick(sender As Object, e As EventArgs)
        Dim testCs = txtConnString.Text.Trim()
        If String.IsNullOrEmpty(testCs) Then Return
        Me.Cursor = Cursors.WaitCursor
        Try
            Using conn As New OleDbConnection(testCs)
                conn.Open()
            End Using
            MessageBox.Show("Connection test succeeded!", "Test Success", MessageBoxButtons.OK, MessageBoxIcon.Information)
        Catch ex As Exception
            MessageBox.Show("Connection test failed: " & ex.Message, "Test Failure", MessageBoxButtons.OK, MessageBoxIcon.Error)
        Finally
            Me.Cursor = Cursors.Default
        End Try
    End Sub
    
    Private Sub SaveDbClick(sender As Object, e As EventArgs)
        Dim newCs = txtConnString.Text.Trim()
        If String.IsNullOrEmpty(newCs) Then Return
        
        Try
            Dim configPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "db_config.txt")
            File.WriteAllText(configPath, newCs)
            Program.connString = newCs
            MessageBox.Show("Database connection saved. The application database schema will be checked and verified.", "Saved")
            Program.InitializeDatabase()
        Catch ex As Exception
            MessageBox.Show("Failed to save connection string: " & ex.Message, "Error")
        End Try
    End Sub
    
    Private Sub SaveStyleClick(sender As Object, e As EventArgs)
        Dim selectedTheme = cmbTheme.SelectedItem.ToString()
        Dim selectedSize = cmbFontSize.SelectedItem.ToString()
        
        ThemeManager.SetTheme(selectedTheme)
        Program.BaseFontSize = Convert.ToSingle(selectedSize)
        
        Program.SaveSetting("AppTheme", selectedTheme)
        Program.SaveSetting("BaseFontSize", selectedSize)
        
        ThemeManager.ApplyTheme(Me)
        Me.Font = New Font("Segoe UI", Program.BaseFontSize)
        
        MessageBox.Show("Visual style applied and saved as defaults.", "Theme Saved", MessageBoxButtons.OK, MessageBoxIcon.Information)
    End Sub
    
    Private Sub WebServerCheckChanged(sender As Object, e As EventArgs)
        Dim enabledVal = If(chkWebServer.Checked, "True", "False")
        Program.SaveSetting("WebServerEnabled", enabledVal)
        If chkWebServer.Checked Then
            Task.Run(Sub() Program.StartWebServer())
        Else
            Program.StopWebServer()
        End If
    End Sub
    
    Private Sub ImageHarvesterClick(sender As Object, e As EventArgs)
        If Program.IsLocked Then
            MessageBox.Show("Database editing is locked. Please unlock first.", "Database Locked")
            Return
        End If
        
        Dim res = MessageBox.Show("Download all external cover URLs locally to local disk storage? This might take some time.", "Start Harvester", MessageBoxButtons.YesNo, MessageBoxIcon.Question)
        If res <> DialogResult.Yes Then Return
        
        Dim progress As New ProgressForm("Harvesting Book Covers")
        progress.Show()
        progress.pb.Value = 0
        
        Me.Cursor = Cursors.WaitCursor
        Try
            Dim booksToHarvest As New List(Of Tuple(Of Integer, String, String, String))()
            Using conn As New OleDbConnection(Program.connString)
                conn.Open()
                Dim cmd As New OleDbCommand("SELECT ID, ISBN, CoverPath, BackPath FROM Books WHERE CoverPath LIKE 'http%' OR BackPath LIKE 'http%'", conn)
                Using reader = cmd.ExecuteReader()
                    While reader.Read()
                        Dim bid = Convert.ToInt32(reader("ID"))
                        Dim isbn = If(reader("ISBN") Is DBNull.Value, "", reader("ISBN").ToString())
                        Dim cp = If(reader("CoverPath") Is DBNull.Value, "", reader("CoverPath").ToString())
                        Dim bp = If(reader("BackPath") Is DBNull.Value, "", reader("BackPath").ToString())
                        booksToHarvest.Add(New Tuple(Of Integer, String, String, String)(bid, isbn, cp, bp))
                    End While
                End Using
                
                If booksToHarvest.Count = 0 Then
                    progress.Close()
                    MessageBox.Show("No external web images to harvest found in current database.", "Harvest Skipped")
                    Return
                End If
                
                progress.pb.Maximum = booksToHarvest.Count
                Dim count = 0
                For Each item In booksToHarvest
                    Dim bid = item.Item1
                    Dim cp = item.Item3
                    Dim bp = item.Item4
                    
                    Dim localCp = cp
                    Dim localBp = bp
                    
                    If cp.StartsWith("http") Then
                        localCp = Program.EnsureLocalImage(bid, cp, "cover")
                    End If
                    If bp.StartsWith("http") Then
                        localBp = Program.EnsureLocalImage(bid, bp, "back")
                    End If
                    
                    If localCp <> cp OrElse localBp <> bp Then
                        Dim cmdU As New OleDbCommand("UPDATE Books SET CoverPath = ?, BackPath = ? WHERE ID = ?", conn)
                        cmdU.Parameters.AddWithValue("?", localCp)
                        cmdU.Parameters.AddWithValue("?", localBp)
                        cmdU.Parameters.AddWithValue("?", bid)
                        cmdU.ExecuteNonQuery()
                        count += 1
                    End If
                    
                    progress.pb.Value += 1
                    progress.lblStatus.Text = String.Format("Downloading images for book {0} of {1}...", progress.pb.Value, booksToHarvest.Count)
                    Application.DoEvents()
                Next
                
                progress.Close()
                MessageBox.Show(String.Format("Finished image harvest! {0} cover images downloaded locally.", count), "Harvest Complete", MessageBoxButtons.OK, MessageBoxIcon.Information)
            End Using
        Catch ex As Exception
            progress.Close()
            MessageBox.Show("Harvester error: " & ex.Message, "Error")
        Finally
            Me.Cursor = Cursors.Default
        End Try
    End Sub
    
    Private Sub LoadUsers()
        lstUsers.Items.Clear()
        Try
            Using conn As New OleDbConnection(Program.connString)
                conn.Open()
                Dim cmd As New OleDbCommand("SELECT Username, Role FROM Users ORDER BY Username", conn)
                Using reader = cmd.ExecuteReader()
                    While reader.Read()
                        lstUsers.Items.Add(String.Format("{0} [{1}]", reader("Username").ToString(), reader("Role").ToString()))
                    End While
                End Using
            End Using
        Catch ex As Exception
            MessageBox.Show("Error loading user list: " & ex.Message)
        End Try
    End Sub
    
    Private Sub AddUserClick(sender As Object, e As EventArgs)
        Dim u = Interaction.InputBox("Enter username for the new account:", "Add Account", "").Trim()
        If String.IsNullOrEmpty(u) Then Return
        
        Dim p = Interaction.InputBox("Enter password for the new account:", "Set Password", "").Trim()
        If String.IsNullOrEmpty(p) Then Return
        
        Dim r = Interaction.InputBox("Enter role (SuperAdmin, Admin, User):", "Assign Role", "User").Trim()
        If String.IsNullOrEmpty(r) Then Return
        
        Try
            Using conn As New OleDbConnection(Program.connString)
                conn.Open()
                Dim cmd As New OleDbCommand("INSERT INTO Users (Username, [Password], Role) VALUES (?, ?, ?)", conn)
                cmd.Parameters.AddWithValue("?", u)
                cmd.Parameters.AddWithValue("?", p)
                cmd.Parameters.AddWithValue("?", r)
                cmd.ExecuteNonQuery()
            End Using
            LoadUsers()
            MessageBox.Show("User account registered successfully!", "Registered")
        Catch ex As Exception
            MessageBox.Show("Failed to create user: " & ex.Message)
        End Try
    End Sub
    
    Private Sub ChangePassClick(sender As Object, e As EventArgs)
        If lstUsers.SelectedItem Is Nothing Then Return
        Dim selected = lstUsers.SelectedItem.ToString()
        Dim uName = selected.Split(" "c)(0)
        
        Dim newPass = Interaction.InputBox("Enter new password for account '" & uName & "':", "Change Password", "").Trim()
        If String.IsNullOrEmpty(newPass) Then Return
        
        Try
            Using conn As New OleDbConnection(Program.connString)
                conn.Open()
                Dim cmd As New OleDbCommand("UPDATE Users SET [Password] = ? WHERE Username = ?", conn)
                cmd.Parameters.AddWithValue("?", newPass)
                cmd.Parameters.AddWithValue("?", uName)
                cmd.ExecuteNonQuery()
            End Using
            MessageBox.Show("Password updated successfully!", "Success")
        Catch ex As Exception
            MessageBox.Show("Failed to update password: " & ex.Message)
        End Try
    End Sub
    
    Private Sub RemoveUserClick(sender As Object, e As EventArgs)
        If lstUsers.SelectedItem Is Nothing Then Return
        Dim selected = lstUsers.SelectedItem.ToString()
        Dim uName = selected.Split(" "c)(0)
        
        If uName.Equals(Program.SessionUser, StringComparison.OrdinalIgnoreCase) Then
            MessageBox.Show("You cannot delete the current logged in administrative account.", "Operation Blocked")
            Return
        End If
        
        If MessageBox.Show("Are you sure you want to remove user account '" & uName & "'?", "Confirm Remove", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) = DialogResult.Yes Then
            Try
                Using conn As New OleDbConnection(Program.connString)
                    conn.Open()
                    Dim cmd As New OleDbCommand("DELETE FROM Users WHERE Username = ?", conn)
                    cmd.Parameters.AddWithValue("?", uName)
                    cmd.ExecuteNonQuery()
                End Using
                LoadUsers()
                MessageBox.Show("User account removed.", "Success")
            Catch ex As Exception
                MessageBox.Show("Failed to remove user: " & ex.Message)
            End Try
        End If
    End Sub
End Class

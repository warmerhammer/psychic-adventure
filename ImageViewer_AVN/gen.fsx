let asm = System.Reflection.Assembly.LoadFrom(@"C:\Users\rodon\AppData\Local\Temp\ivbuild\ImageViewer_AVN.dll")
let t = asm.GetType("ImageViewer_AVN.Services.GameProcessService")
let m = t.GetMethod("BuildOverlayScript", System.Reflection.BindingFlags.NonPublic ||| System.Reflection.BindingFlags.Static)
let dir = t.GetMethod("GetSceneCaptureFolder").Invoke(null, [| box (System.Guid.Parse "D7231636-D4F0-460C-99B8-9B272D920D3A") |]) :?> string
System.IO.Directory.CreateDirectory(dir) |> ignore
let s = m.Invoke(null, [| box dir; box (System.Guid.Parse "D7231636-D4F0-460C-99B8-9B272D920D3A") |]) :?> string
System.IO.File.WriteAllText(@"C:\Program Files (x86)\Steam\steamapps\common\Much Bigger Than my Boyfriend\game\zz_imageviewer_overlay.rpy", s, System.Text.UTF8Encoding(false))
printfn "%s" s

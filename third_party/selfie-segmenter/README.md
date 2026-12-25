# person-mask.bin - Google's Selfie Segmenter

The model behind Blur background and Remove background in Scenes. It looks at a picture of 256 by 256 points and says
for each point how sure it is that it belongs to a person. `Scenes/Core/PersonModel.cs` runs it, on Windows and Linux
alike, without a machine learning package. KillerShot carries it inside the program and never downloads it.

| | |
|---|---|
| Model | Selfie Segmenter (square), float16, version 1, by Google's MediaPipe team |
| Source | storage.googleapis.com/mediapipe-models/image_segmenter/selfie_segmenter/float16/1/selfie_segmenter.tflite |
| Source file | 249,537 bytes, sha256 `191ac9529ae506ee0beefa6b2c945a172dab9d07d1e802a290a4e4038226658b` |
| person-mask.bin | 215,398 bytes, sha256 `8c5e569b6da838359e7352d16549a81a0e2c9ac46de5ed4d9a745ca65d98a491` |
| License | Apache 2.0, `LICENSE-SelfieSegmenter.txt`, as Google's model card says (May 6, 2021) |

`convert.py` makes `person-mask.bin` from Google's file, with the same weights and the same steps in a format of our own.
It refuses any other source file, and running it again gives the same bytes:

```powershell
python third_party\selfie-segmenter\convert.py selfie_segmenter.tflite third_party\selfie-segmenter\person-mask.bin
```

## Compared with Google's own program, December 24, 2026

LiteRT 2.5.0 ran the original file, and `PersonModel.cs` ran ours, on the same portrait. After nine of the steps, from
the first layers to the mask, the largest difference was 0.0008 where the numbers go up to 823, and 0.00001 in the mask.
It is the same with and without AVX. `Tests/PersonMask` keeps LiteRT's masks of two drawn pictures and checks ours
against them:

```powershell
dotnet run --project Tests\PersonMask -c Release
```

## What it can and can't do

- It is made for one or a few people within about 4 meters of a camera.
- Things in front of the body mostly stay, but can get holes. What sticks out past it is often cut off, such as the
  headstock of a guitar.
- Loose hair is trimmed, and a person in dark clothes in a dark room can go missing in part.
- It can take a dog, a doll or a statue for a person.

namespace CK.SemesterProject.Rendering
{
    // 화면 안티앨리어싱 방식. 숫자는 저장 값으로 쓰이므로 바꾸지 않는다.
    // 1은 예전의 SMAA였다. 지금은 없는 값이라, 1로 저장돼 있던 설정은 기본값(FSR 2)으로 읽힌다.
    public enum AntiAliasingMode
    {
        // 끄기.
        Off = 0,
        // AMD FSR 2(기본값). 여러 프레임을 모아 다듬는다. 지원하지 않는 기기에서는 URP TAA로 대신한다.
        Fsr2 = 2,
        // 슈퍼샘플링. 화면을 더 높은 해상도로 그린 뒤 줄이고 TAA를 더한다. FSR 2보다 선명하고 그만큼 무겁다.
        SuperSampling = 3,
    }
}

# 화면 문구 편집기(홈페이지 관리)가 보여 줄 기본 문구를 각 화면의 <PageIntro> 내용에서 뽑아 PageDefaults.cs로 만든다.
# 사용 : perl tools/gen-page-defaults.pl   (화면의 설명 문구를 고친 뒤 다시 실행)
use strict; use warnings; use utf8;
use open qw(:std :encoding(UTF-8));
my $dir = 'src/APSFlow.Web/Components/Pages';
my %texts;
for my $f (sort glob("$dir/*.razor $dir/*/*.razor")) {
    open my $fh, '<', $f or die; local $/; my $s = <$fh>; close $fh;
    while ($s =~ m{<PageIntro Href="([^"]*)"[^>]*>(.*?)</PageIntro>}sg) {
        my ($href, $t) = ($1, $2);
        $t =~ s{<b>(.*?)</b>}{**$1**}sg;
        $t =~ s{<[^>]+>}{}g;
        $t =~ s{\@\((?:[^()]|\((?:[^()]|\([^()]*\))*\))*\)}{…}g;   # @( ... ) 식
        $t =~ s{\@[A-Za-z_][\w.]*(?:\([^)]*\))?}{…}g;               # @Sim.X 식
        $t =~ s{&amp;}{&}g; $t =~ s{&lt;}{<}g; $t =~ s{&gt;}{>}g;
        $t =~ s{\s+}{ }g; $t =~ s{^\s+|\s+$}{}g;
        $texts{$href} = $t;
    }
}
open my $out, '>', 'src/APSFlow.Web/Services/PageDefaults.cs' or die;
print $out "// 자동 생성 파일 : perl tools/gen-page-defaults.pl\n// 각 화면 <PageIntro>의 기본 문구 (홈페이지 관리 화면에서 기본값으로 보여 준다). … 은 화면에서 계산하는 값.\n";
print $out "namespace APSFlow.Web.Services;\n\npublic static class PageDefaults\n{\n    public static IReadOnlyDictionary<string, string> Sub { get; } = new Dictionary<string, string>\n    {\n";
for my $k (sort keys %texts) { (my $v = $texts{$k}) =~ s/(["\\])/\\$1/g; print $out "        [\"$k\"] = \"$v\",\n"; }
print $out "    };\n}\n";
close $out;
print scalar(keys %texts), " pages\n";

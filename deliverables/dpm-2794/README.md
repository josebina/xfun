# 《清代宫史求实》故宫博物院扫描资料核验

## 交付文件

| 文件 | 内容 |
| --- | --- |
| [qinggong-shuifa.pdf](qinggong-shuifa.pdf) | 刘月芳《清宫水法》完整 7 页，保留原站 OCR 字层 |
| [originals-partial.zip](originals-partial.zip) | 399 份原始单页 PDF，保留原名与字节 |
| [publication-partial.pdf](publication-partial.pdf) | 399 页可取得扫描，按原编号排序，附 37 条核对过的篇名书签 |
| [citation.md](citation.md) · [catalog-cover.jpg](catalog-cover.jpg) | 原始出处、故宫出版目录、彩色封面及 GB/T 7714 暂引 |
| [front-matter.pdf](front-matter.pdf) · [front-matter-originals.zip](front-matter-originals.zip) | 补查取得的 7 页封面、前言和目录 |
| [download-verification.csv](download-verification.csv) · [failed_pages.csv](failed_pages.csv) | 逐号请求与完整性记录，含主站和官方图片域名链接 |
| [dpm_2794.py](dpm_2794.py) · [bookmarks.json](bookmarks.json) | 可续跑下载和打包脚本，附篇名与文件编号表 |
| [dpm-2794-research-kit.zip](dpm-2794-research-kit.zip) | 文章、前置页、出处、报告、清单与脚本的轻量压缩包。两份大文件分别下载 |

## 来源与核验范围

故宫博物院官网《清宫水法》阅读器将原始出处标为《清代宫史求实》，列出资源 2794 的 T00191_00.pdf 至 T00197_00.pdf。题署、印刷页码 191–197、跨页正文和尾注均已核对。T00190 是前篇的注释。T00198 是尚洪英《清代最后一座帝王陵墓》的首页。

以 T00001–T00458 为连续核验范围。T00001 已是王树卿在清宫史研究会第二次学术讨论会开幕式上的发言，印刷第 1 页。补查取得了分别以 A、B、C 开头的封面、前言和目录，共 7 页。王树卿前言末署“1992年春”，说明此书是 1991 年 7 月在承德避暑山庄举行的清宫史研究会第二届学术讨论会论文集。《清代皇宫陵寝》1995 年 6 月前言把本书列为已出版，故本书纸本出版线索可优先核查 1992 年春至 1995 年 6 月。T00458 的页尾仍是续文，目录最后一篇从第 462 页起。T00459 和后续若干探测地址未返回 PDF，因此纸本总页数、完整数字化范围、正式出版地、纸本出版年和 ISBN 仍待核实。

故宫「出版物」条目及其彩色封面署清代宫史研究会、紫禁城出版社。该条目列表的「2016-10」与详情页网页日期相符，现有材料仍无法确定纸本版次与具体出版年。 [故宫图书详情](https://www.dpm.org.cn/journal_detail/106803.html)

[故宫博物院《清宫水法》阅读器](https://www.dpm.org.cn/building/talk/224125.html) · [印刷第 1 页](https://www.dpm.org.cn/Uploads/pdf/2794/T00001_00.pdf) · [印刷第 458 页](https://www.dpm.org.cn/Uploads/pdf/2794/T00458_00.pdf)

## 下载与完整性检查

- 逐号核验 458 个编号，取得 399 页。可取得范围为 1–127、158–293、323–458。缺失 59 个编号，分布为 128–157、294–322。
- 主站与阅读器采用的 img.dpm.org.cn 均已对范围内的缺页逐号核验。主站结果为 404 共 59 个，官方图片域名结果为 404 共 59 个。云端 Chromium 打开 T00128 时也显示故宫站内 404 页。
- 收到的 PDF 均检查文件头、结束标记、每文件一页、无需输入密码和可渲染性。使用 SHA-256 检查原文件和渲染预览是否重复。页面按原文件编号编排，沿用编号作为 PDF 页标签。人工查看了书签所指篇名、文章边界、缺页相邻页和 OCR 页脚存疑的页面。T00170 和 T00343 的页脚文字识别有误，已回看扫描图确认印刷页码为 170 和 343。
- 合并直接复制 PDF 页面。逐页比对合并前后的预览、原压缩图像流和文字。原件 ZIP 逐项检查 CRC 和 SHA-256。保留原有 OCR，399 页带可检索文字。扫描水印和图像保持原样，未做有损压缩。
- 合并版保留编号缺口。故宫博物院的原有 OCR 可能误识别字形和页码，引文以扫描内容为准。正文合并版篇名书签取自所核对的原页。补查取得的原书目录见前置页 PDF。
- 故宫博物院网站版权声明要求注明作者及来源。各扫描来源为故宫博物院网站，篇名及署名以原页为据。 [版权声明](https://www.dpm.org.cn/bottom/privacy/236341.html)

## 可续跑

脚本使用 Python 3 和 PyMuPDF。它先检查 robots.txt，再按编号顺序发起请求，两次请求的起始时间至少相隔两秒。指定官方图片域名可复查缺页。已有有效 PDF 保存在 originals 目录，重新运行会核验并跳过。离线模式只处理已有文件。

~~~bash
python3 dpm_2794.py /workspace/scratch/dpm-2794 --last 458 --article 191 197
python3 dpm_2794.py /workspace/scratch/dpm-2794 --last 458 --host img.dpm.org.cn
python3 dpm_2794.py /workspace/scratch/dpm-2794 --offline --last 458 --article 191 197 --partial --bookmarks bookmarks.json
~~~

每次运行会写入 verification.csv 和 failed_pages.csv，切换主机前可保存上一次运行日志。存在缺页时退出码为 1。使用 --partial 生成标明不完整的合并本与原件 ZIP。T00458 是本次连续核验范围的上限及目前取得的最高编号。

## 文件校验值

~~~text
f367aaf6abd7be5513fa3f8b40c516bd6776a136df6f46253379f275cf6aa978  publication-partial.pdf
4826d1b1c4aaa5a2b8cf6b3aeeaa2ef93b5cb9bb7c857f170bdd1df257dba145  originals-partial.zip
dbeb14c0b304b13f739dd874e42ef1560f12f806318ac95cbfd1df3197a2e03c  qinggong-shuifa.pdf
~~~
